# Databases: SQL Server and PostgreSQL

## Contents
- [Execution strategies](#execution-strategies)
- [What is retried](#what-is-retried)
- [Transactions](#transactions)
- [Unknown commit outcome](#unknown-commit-outcome)
- [Connection settings](#connection-settings)
- [Failover, pools and overload](#failover-pools-and-overload)
- [Without EF Core](#without-ef-core)

## Execution strategies

```csharp
// PostgreSQL
options.UseNpgsql(connectionString, npgsql => npgsql
    .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null)
    .CommandTimeout(15));

// SQL Server and Azure SQL
options.UseSqlServer(connectionString, sql => sql
    .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)
    .CommandTimeout(15));
```

- Delay before retry *n* (0-based): (2ⁿ − 1) seconds × a random factor of 1 to 1.1, capped by `maxRetryDelay` (EF Core
  source; measured: 0 ms before the first retry, then the cap). With the defaults (6 retries, 30 s cap) the waits add
  up to about 0 + 1 + 3 + 7 + 15 + 30 = 56 s: lower them on request paths, keep them in background jobs.
- With a retrying strategy, EF Core **buffers** query results (to replay them), which raises memory for large results;
  stream large reads in batches.
- `RetryLimitExceededException` wraps the last failure when the retries run out: map it to 503 like other dependency
  failures.

## What is retried

Verified with the real providers against a port that refuses connections (EF Core 10.0.15, Npgsql 10.0.4,
Microsoft.Data.SqlClient 6.1.7):

| Operation | PostgreSQL | SQL Server (10061 refused) |
|---|---|---|
| LINQ query, `SaveChanges`, `ExecuteUpdate`, `ExecuteDelete`, `SqlQueryRaw` | Retried | Not retried: 10061 is not in the transient list |
| `ExecuteSqlRaw` / `ExecuteSql` | **Not retried** (raw SQL may not be safe to repeat) | Not retried |
| `BeginTransaction` outside the strategy | Not retried | Not retried |

PostgreSQL (`NpgsqlException.IsTransient`, verified): connection failures (`08001`, `08006`), `40001` serialization
failure, `40P01` deadlock, `53300` too many connections, `57P01` admin shutdown, `57P03` cannot connect now, `55P03`
lock not available are transient; `23505` unique violation, `42P01` undefined table, `57014` statement timeout or
cancellation, `25P02` aborted transaction are not.

SQL Server (`SqlServerTransientExceptionDetector`, EF Core 10 source): about 200 numbers, among them 1205 deadlock
victim, 10053/10054/10060 connection broken or timed out, 233/64/20 connection errors, 4060 database unavailable,
40197/40501/40613 and 49918–49920 Azure SQL reconfiguration and throttling. Not in the list:

- **10061** (connection refused, for example while the server restarts): add it to `errorNumbersToAdd` when the
  server can be briefly unreachable (verified: retried once added).
- **-2** (timeout): covers connect **and** command timeouts; retrying a command that timed out because the query is
  slow repeats the load. Add it only for workloads whose commands are short and safe to repeat (verified: with
  `Connect Timeout=2`, three attempts against a silent server took 16 s).

`SqlException.IsTransient` is always `false` (SqlClient does not implement it); classify by `Number`.

## Transactions

A retrying strategy replays one operation at a time; a transaction opened with `BeginTransaction` spans several, so EF
Core refuses it ("does not support user-initiated transactions") unless the whole unit runs inside the strategy:

```csharp
IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
await strategy.ExecuteAsync(async () =>
{
    // Each attempt starts from a clean state: a new context, or reload what the previous attempt changed.
    await using OrdersDbContext attempt = await contextFactory.CreateDbContextAsync(cancellationToken);
    await using IDbContextTransaction transaction = await attempt.Database.BeginTransactionAsync(cancellationToken);
    // ... queries and SaveChangesAsync ...
    await transaction.CommitAsync(cancellationToken);
});
```

- Raw SQL that must survive transient failures goes inside `strategy.ExecuteAsync(...)` as well, if it is safe to repeat.
- `TransactionScope` (ambient transactions) works the same way inside the strategy.
- Serializable or repeatable-read transactions fail with `40001` (PostgreSQL) or 1205 (SQL Server) under contention;
  the strategy replays the whole delegate, so keep it free of side effects outside the database (no HTTP calls, no
  messages; use an outbox).

## Unknown commit outcome

If the connection drops **while committing**, the client cannot know whether the transaction committed. The strategy
retries as if it had not: with store-generated keys the row is inserted twice (verified with a simulated lost
acknowledgment: two rows).

| Option | How | When |
|---|---|---|
| Client-chosen keys | The client sends the identifier (`PUT /orders/{id}`); a repeat hits the primary key | Creating resources |
| `SaveChangesOnceAsync` (kit) | Saves the changes plus a `ProcessedOperation(scope, key)` row in one transaction; on a commit failure the strategy checks that row instead of replaying | Any write with an operation key: idempotency keys, message ids |
| `ExecuteInTransactionAsync` with your own `verifySucceeded` | Check a business fact (the row exists) | When such a fact is cheap to query |
| Fail and reconcile | Report "outcome unknown" and let a reconciliation job decide | Rare, high-value operations |

```csharp
db.Orders.Add(order);
db.PendingNotifications.Add(new PendingNotification { OrderId = order.Id });   // outbox row, same transaction
bool applied = await db.SaveChangesOnceAsync("create-order", order.Id.ToString("D"), timeProvider, cancellationToken);
if (!applied)
{
    // Applied before (a client retry or redelivery, or a concurrent delivery that committed first): answer as then.
}
```

- `OnModelCreating`: `modelBuilder.AddProcessedOperations();` then add a migration (primary key `(Scope, Key)`, ASCII
  columns of 100 and 255 characters, index on `ProcessedAt`).
- Verified: lost acknowledgment → one row; the same operation again → `false` and nothing saved; a concurrent delivery
  that commits between the check and the insert → `false`; the same key in another scope → a separate operation.
- Purge old rows (`PurgeProcessedOperationsAsync(cutoff)`) from a scheduled job, keeping them longer than any client or
  broker may repeat the operation.
- The verification query needs the database: if it also fails, the strategy keeps retrying it within its limits.

## Connection settings

| PostgreSQL (Npgsql) | Default | Recommended | Purpose |
|---|---|---|---|
| `Timeout` | 15 s | 5 s | Opening a connection |
| `Command Timeout` | 30 s | 15–30 s (or `CommandTimeout` in EF) | One command |
| `Keepalive` | 0 (off) | 30 s | Detects dead connections behind NAT and load balancers |
| `Maximum Pool Size` | 100 | Below the server's `max_connections` divided by the instances | Bounds connections |
| `Host=a,b;Target Session Attributes=primary` | — | With replicas | Connects to whichever host is the primary after a failover |

| SQL Server (SqlClient) | Default | Recommended | Purpose |
|---|---|---|---|
| `Connect Timeout` | 15 s | 5 s | Opening a connection |
| `CommandTimeout` (EF) | 30 s | 15–30 s | One command |
| `ConnectRetryCount` / `ConnectRetryInterval` | 1 / 10 s | Keep, or 0 next to EF retries | Reconnects a broken idle connection; the EF Core documentation's example sets 0 so only one layer retries |
| `MultiSubnetFailover=True` | false | With availability group listeners | Tries all listener IPs in parallel after a failover |
| `Max Pool Size` | 100 | Sized from the server's capacity | Bounds connections |

Verified: a server that accepts connections and never answers costs one connect timeout per attempt (Npgsql
`Timeout=1`, two retries: about 3 s in total), so the connect timeout times the attempts bounds the wait.

## Failover, pools and overload

- During a failover the first commands fail with connection errors; the strategy's retries with backoff span the
  switch (tens of seconds on managed services): keep `maxRetryDelay` and the total wait within the request budget, and
  let background work retry longer.
- Pool exhaustion ("timeout obtaining a connection from the pool") means slow queries or connections not returned, not a
  transient fault: retrying makes it worse. Find the cause; bound the work that holds connections (concurrency limits
  on expensive endpoints).
- A database that is overloaded answers slowly before it fails: command timeouts plus a circuit breaker around
  expensive optional queries (reports, searches) keep the essential ones running.
- The database check (`AddDbContextCheck<T>`) goes to a dependencies endpoint for dashboards and alerts, never to
  liveness or readiness: the database is shared, so its outage would remove every instance at once
  ([inbound-protection.md](inbound-protection.md#health-probes)).

## Without EF Core

ADO.NET or Dapper calls get no execution strategy. Wrap idempotent statements in a dependency pipeline:

```csharp
builder.Services.AddDependencyResiliencePipeline("reporting-db", builder.Configuration.GetSection("Dependencies:ReportingDb"),
    exception => exception is NpgsqlException { IsTransient: true } || TransientFailures.IsNetworkFailure(exception));

IReadOnlyList<SalesRow> rows = await pipeline.ExecuteAsync(
    static async (state, token) =>
    {
        await using NpgsqlConnection connection = await state.DataSource.OpenConnectionAsync(token);
        return await state.Repository.ReadSalesAsync(connection, state.Day, token);
    },
    (DataSource: dataSource, Repository: repository, Day: day),
    cancellationToken);
```

For SQL Server, classify `SqlException` by `Number` (1205, 10053, 10054, 10060, 40613 …): `IsTransient` is always
`false`. Open the connection inside the delegate, so each attempt gets a fresh one.
