# Distributed locks

## Contents
- [Efficiency or correctness](#efficiency-or-correctness)
- [The single-instance algorithm](#the-single-instance-algorithm)
- [Using RedisDistributedLock](#using-redisdistributedlock)
- [Leases, renewal and lost locks](#leases-renewal-and-lost-locks)
- [Fencing tokens](#fencing-tokens)
- [Redlock](#redlock)
- [Database locks instead of Redis](#database-locks-instead-of-redis)
- [Singleton jobs and leader election](#singleton-jobs-and-leader-election)
- [Choosing](#choosing)

## Efficiency or correctness

| Kind | If two holders run at once | Mechanism |
|---|---|---|
| **Efficiency** | Wasted work (an email twice, a report computed twice) | A Redis lock is enough |
| **Correctness** | Corrupted or duplicated data (two shipments for one order, a double charge) | A Redis lock **plus** a check in the data store: fencing token, concurrency token, unique constraint, or a database lock |

A Redis lock is a lease. It can be lost while its holder still believes it holds it: a garbage
collection or process pause longer than the lease, a network partition, a failover to a replica that
had not received the key (replication is asynchronous), or a clock jump on the server. The Redis
documentation itself recommends fencing tokens for correctness (Kleppmann 2016; antirez's reply
agrees that pauses affect every auto-expiring lock).

## The single-instance algorithm

From the Redis documentation:

1. **Acquire**: `SET lock-key <random-token> NX PX <lease-ms>`: only if absent, with an expiry.
2. **Work** for less than the lease, or renew it.
3. **Release**: delete the key **only if** its value is still your token (Lua compare-and-delete;
   natively `DELEX key IFEQ token` on Redis 8.4+ or `DELIFEQ key token` on Valkey 9+). A plain `DEL`
   can delete the lock of the next owner after yours expired.

StackExchange.Redis implements it (MIT, covered by the integration tests):

| Method | Does |
|---|---|
| `LockTakeAsync(key, token, expiry)` | `SET key token PX expiry NX` |
| `LockExtendAsync(key, token, expiry)` | Extends only if the value is `token` |
| `LockReleaseAsync(key, token)` | Deletes only if the value is `token` (`DELEX IFEQ` when the server supports it, otherwise a `WATCH`/`MULTI` transaction with a condition; it does not use Valkey's `DELIFEQ`) |

Behind a proxy that does not support transactions, the release and extension fall back to plain
`DEL`/`EXPIRE` and lose the token check: avoid such proxies for locks.

## Using RedisDistributedLock

```csharp
await using DistributedLockHandle? handle = await locks.TryAcquireAsync(
    resourceType: "report",
    resourceId: reportId.ToString("N"),
    leaseTime: TimeSpan.FromSeconds(30),
    waitTime: TimeSpan.FromSeconds(5),
    cancellationToken);
if (handle is null)
{
    // Another instance holds it for the whole wait.
    return ReportErrors.AlreadyRunning;
}

await GenerateAsync(reportId, handle.LostToken);
```

- `TryAcquireAsync` retries with exponential backoff and jitter until `waitTime`; `TimeSpan.Zero`
  tries once.
- The handle renews the lease every third of it while alive and releases it (owner-checked) on
  dispose.
- Pass `handle.LostToken` to the work: it is canceled when a renewal fails, when another owner holds
  the key, and when no renewal was confirmed within 90% of the lease (the server may be unreachable,
  so the handle cannot know; it assumes the worst).
- `RedisDistributedLock` acquires the lock and increments the fencing counter in **one** script: a
  holder can never get a lower token than a later holder, and a failure never leaves a lock without
  its handle (if the outcome is unknown, it releases the lock by token and rethrows).
- Lock granularity: one lock per resource (`report:42`), not one global lock; the key comes from
  validated identifiers.

## Leases, renewal and lost locks

| Choice | Guidance |
|---|---|
| Lease time | Several times the longest expected pause (GC, network); 10 to 60 seconds is typical with renewal |
| Renewal | Every third of the lease (`RedisDistributedLock` does it); stop working when `LostToken` fires |
| Work without renewal | Only when the work is much shorter than the lease |
| Wait time | Short for request paths (fail fast, return 409 or retry later); longer for background jobs |

Losing the lock is not exceptional: treat `LostToken` as "stop, another holder may be running" and
make the last write safe with a fencing token.

## Fencing tokens

Every acquisition gets a number that only increases (`INCR` on a counter key per resource,
`DistributedLockHandle.FencingToken`). The data store remembers the highest token it accepted and
rejects writes with a lower one:

```csharp
// Reports.LastFencingToken: bigint NOT NULL DEFAULT 0.
int updated = await dbContext.Reports
    .Where(report => report.Id == reportId && report.LastFencingToken < handle.FencingToken)
    .ExecuteUpdateAsync(setters => setters
        .SetProperty(report => report.Status, ReportStatus.Published)
        .SetProperty(report => report.LastFencingToken, handle.FencingToken), cancellationToken);
if (updated == 0)
{
    // A newer lock holder already wrote: this holder lost the lock; discard its work.
    return ReportErrors.SupersededByNewerProcess;
}
```

- The check and the write are one atomic `UPDATE`.
- The counter key has no TTL and must not be evicted or lost (eviction and persistence rules in
  [connection-and-keys.md](connection-and-keys.md#eviction)). If it is lost, it restarts at 1 and
  every new holder's token is below the stored `LastFencingToken`: all writes are rejected as
  superseded until the counter catches up, an outage rather than corruption.
- When that outage is unacceptable, generate the token in the database, in the same row the write
  checks:

```sql
-- PostgreSQL: claim the next token for the resource; the write later checks it.
UPDATE reports SET fencing_token = fencing_token + 1 WHERE id = @id RETURNING fencing_token;
```

- One counter per resource without TTL grows with the number of resources ever locked; for
  unbounded sets of resources, prefer the database token.
- Where a natural version exists (the row's concurrency token), it plays the same role.

## Redlock

Redlock acquires the lock on a majority of N (typically 5) **independent** masters within the lease
and computes the remaining validity (lease minus elapsed time minus clock drift). It assumes bounded
clock drift and process pauses, and needs persistence with `fsync=always` or delayed restarts to
survive crashes.

- It improves availability (no single server), not the correctness problem: pauses still let two
  holders overlap, so fencing is still required for correctness.
- It needs five independent servers to operate; most services do not need it.
- `RedLock.net` (MIT) has had no release since April 2022; `DistributedLock.Redis` (MIT) implements a
  RedLock variant over one or several databases with automatic extension.

## Database locks instead of Redis

When the database is the only shared component, or the lock protects database work, use the
database: the lock and the data share one transaction and one failure domain.

```sql
-- PostgreSQL: transaction-scoped advisory lock (released on commit or rollback).
SELECT pg_try_advisory_xact_lock(hashtextextended('report:42', 0));

-- SQL Server: transaction-owned application lock (0 or 1 = acquired; negative = not acquired).
DECLARE @result int;
EXEC @result = sp_getapplock @Resource = N'report:42', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;
```

```csharp
// EF Core 10, PostgreSQL: the lock lives as long as the transaction. With EnableRetryOnFailure, the transaction runs
// inside the execution strategy, and the whole unit (lock and work) repeats after a transient failure.
IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();
await strategy.ExecuteAsync(async () =>
{
    await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
    bool acquired = await dbContext.Database
        .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({"report:" + reportId}, 0)) AS \"Value\"")
        .SingleAsync(cancellationToken);
    if (acquired)
    {
        // ... the work, then SaveChangesAsync ...
        await transaction.CommitAsync(cancellationToken);
    }
});
```

- `DistributedLock.Postgres` and `DistributedLock.SqlServer` (MIT) wrap both, including
  transaction-scoped variants.
- Database locks hold a connection for their duration: keep them short.
- Row locks (`SELECT ... FOR UPDATE` in PostgreSQL, `UPDLOCK` in SQL Server) lock exactly the rows
  being changed and need no extra key.

## Singleton jobs and leader election

For "only one instance runs this scheduled job":

1. Each instance's `BackgroundService` tries `TryAcquireAsync("job", "nightly-export", lease, TimeSpan.Zero)`
   at each tick.
2. The winner runs the job with `LostToken`; the others skip the tick.
3. The job itself is idempotent (it can resume or repeat safely), because a lost lock or a crash can
   make it run twice.

For long-lived leadership (a single consumer for a partition), keep the lock with renewal and step
down when `LostToken` fires; Kubernetes `Lease` objects or the database are alternatives when Redis
is not already in the system.

## Choosing

| Situation | Choice |
|---|---|
| Avoid duplicate background work across instances | `RedisDistributedLock` |
| Avoid duplicate work that writes to the database | `RedisDistributedLock` + fencing token or concurrency token in the `UPDATE` |
| The work is a database transaction | `pg_advisory_xact_lock` / `sp_getapplock` or row locks |
| Users holding records for minutes | Resource claims ([resource-claims.md](resource-claims.md)), not locks |
| Exactly-once effect of a request or message | Idempotency ([duplicate-processing.md](duplicate-processing.md)) |
