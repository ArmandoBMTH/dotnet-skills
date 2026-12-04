---
name: dotnet-redis-patterns
description: Designs, implements and reviews Redis-compatible patterns in C# 14 / .NET 10 services that run several instances - caching consistent with a SQL Server or PostgreSQL database (HybridCache with Redis as L2, cross-instance invalidation, invalidate after commit, TTL with jitter, versioned keys), distributed locks so only one instance processes a resource (SET NX PX, owner token, lease renewal, fencing tokens checked by the database, Redlock caveats), per-user resource claims (who holds a record and until when), and duplicate-processing prevention (idempotency keys, Streams consumer groups, database queues with SKIP LOCKED). Valkey is the only supported server, self-hosted or managed (BSD-3-Clause; Redis 7.4+ and 8 are not permissive). Covers the shared connection, key naming, eviction and security. Ships verified reusable code, Valkey integration tests (Testcontainers) and an audit script. Use whenever a service caches data, coordinates work across instances, locks resources or must avoid duplicate processing.
when_to_use: Trigger on "Redis", "Valkey", "ElastiCache", "Memorystore", "StackExchange.Redis", "distributed cache", "HybridCache", "IDistributedCache", "cache invalidation", "stale cache", "distributed lock", "Redlock", "fencing token", "only one instance", "leader election", "lock a record", "resource claim", "someone is editing", "double processing", "duplicate execution", "idempotency key", "consumer group", "SKIP LOCKED", "sp_getapplock", "advisory lock", "cache stampede".
argument-hint: "[service, cache, lock, claim or duplicate-processing question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# Redis patterns for .NET 10 services

Goal: several instances of the same application share data and coordinate through a
Redis-compatible server **without** serving stale data, without two instances doing the same
work, and without two users overwriting each other, while the **database remains the source of
truth**.

Arguments received: $ARGUMENTS

## Principles

1. **The database is the source of truth; Redis is a fast, losable copy.** Anything in Redis can
   disappear (eviction, restart, failover). Design so that losing it costs performance or a retry,
   never correctness.
2. **Locks are for efficiency; correctness belongs to the data store.** A Redis lock can be lost
   while its holder still works (pauses, partitions, failover). When a duplicate write would corrupt
   data, the write itself must check a fencing token, a concurrency token or a unique constraint
   (Redis documentation, Kleppmann).
3. **One shared connection.** One `ConnectionMultiplexer` per application, async APIs only,
   `abortConnect=false`, settings and secrets from configuration.
4. **Every key has an owner, a prefix and a lifetime.** `{app}:{area}:{id}` from validated
   identifiers, a TTL on every cache, lock, claim and idempotency key.
5. **Write to the database, then invalidate the cache, in every instance.** HybridCache has no
   backplane in .NET 10: broadcast invalidations and keep the in-memory level short-lived.
6. **Only the owner releases.** Locks, claims and idempotency records are released by the owner's
   token in one atomic operation, never with a plain `DEL`.
7. **Duplicates are expected.** Retries, redeliveries and failovers happen: idempotency keys and
   database constraints make the second execution harmless.
8. **Valkey is the only server**, self-hosted or as a managed service (BSD-3-Clause). Redis 7.4 and
   later are under RSAL/SSPL/AGPL; other compatible servers are not used, so production and tests
   run the same engine ([references/server-and-licensing.md](references/server-and-licensing.md)).

## Choosing the pattern

| Need | Pattern | Asset | Reference |
|---|---|---|---|
| Read-heavy data shared by instances | Cache-aside with HybridCache (L1 memory + L2 Redis), invalidation broadcast | `HybridCacheInvalidationBus` | [caching.md](references/caching.md) |
| Cache never contradicts the database for long | Commit, then invalidate; short TTLs; versioned keys | — | [cache-database-consistency.md](references/cache-database-consistency.md) |
| Only one instance runs a job or processes a resource | Distributed lock with lease renewal | `RedisDistributedLock` | [distributed-locks.md](references/distributed-locks.md) |
| A duplicate write would corrupt data | Lock + fencing token checked in the `UPDATE` | `DistributedLockHandle.FencingToken` | [distributed-locks.md](references/distributed-locks.md#fencing-tokens) |
| A user works on a record and others must wait | Resource claim with holder and expiry + concurrency token in the database | `RedisResourceClaims` | [resource-claims.md](references/resource-claims.md) |
| A retried request or redelivered message must run once | Idempotency key + database unique key | `RedisIdempotencyStore` | [duplicate-processing.md](references/duplicate-processing.md) |
| Distribute work items among instances | Database queue (`SKIP LOCKED` / `READPAST`) or Redis Streams consumer groups | — | [duplicate-processing.md](references/duplicate-processing.md#distributing-work) |
| The database is the only shared component | Database locks (`pg_advisory_xact_lock`, `sp_getapplock`) instead of Redis | — | [distributed-locks.md](references/distributed-locks.md#database-locks-instead-of-redis) |

## Workflow

- [ ] 1. **Server**: Valkey, self-hosted or managed (ElastiCache or Memorystore for Valkey); separate instances
      for cache (`allkeys-lru`) and coordination keys (`noeviction`): eviction is per instance, so a database number
      does not separate them.
- [ ] 2. **Connection**: `AddRedisPatterns(configuration, keyPrefix, cacheConfiguration: …)` registers the shared
      connection, HybridCache with Redis L2, the invalidation bus and the coordination services
      ([references/connection-and-keys.md](references/connection-and-keys.md)).
- [ ] 3. **Classify each use**: cache, efficiency lock, correctness lock, user claim, idempotency or
      work distribution, with the table above.
- [ ] 4. **Back each one with the database**: concurrency token, fencing column, unique key or
      processed-message table.
- [ ] 5. **Set lifetimes**: TTL and jitter for caches, lease and renewal for locks, duration and
      heartbeat for claims, processing timeout and retention for idempotency.
- [ ] 6. **Test with a real server**: the Valkey Testcontainers fixture of `assets/tests` (needs
      Docker), including lock loss, expiry and two application instances ([references/testing.md](references/testing.md)).
- [ ] 7. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-redis.sh <path>`.

## Example: one job per resource, safe even if the lock is lost

```csharp
await using DistributedLockHandle? handle = await locks.TryAcquireAsync(
    "report", reportId.ToString(), leaseTime: TimeSpan.FromSeconds(30), waitTime: TimeSpan.Zero, cancellationToken);
if (handle is null)
{
    // Another instance is processing this report: nothing to do.
    return;
}

Report report = await reports.GetAsync(reportId, handle.LostToken);
byte[] document = await renderer.RenderAsync(report, handle.LostToken);

// The database rejects the write if a newer lock holder already wrote (fencing token).
int updated = await dbContext.Reports
    .Where(item => item.Id == reportId && item.LastFencingToken < handle.FencingToken)
    .ExecuteUpdateAsync(setters => setters
        .SetProperty(item => item.Document, document)
        .SetProperty(item => item.LastFencingToken, handle.FencingToken), handle.LostToken);
```

## What not to do

- A `ConnectionMultiplexer` per request or per class; `.Result`/`.Wait()` on Redis calls.
- `SET key value NX` without an expiry, or releasing a lock with `DEL`: a crash leaves it forever, or
  one owner deletes another owner's lock.
- Trusting a Redis lock for correctness without a fencing token or database check.
- Updating or deleting the cache **before** the database commit; caching inside a transaction that
  may roll back.
- Relying on `HybridCache.RemoveAsync`/`RemoveByTagAsync` to clear other instances: the other
  instances keep their memory copy, and keep accepting old tagged entries even from Redis (verified).
- Setting `RedisCacheOptions.ConnectionMultiplexerFactory` with HybridCache: consumers received
  different HybridCache instances and missed tag invalidations (verified); use `ConfigurationOptions`.
- `KEYS` (or iterating the whole keyspace) in request paths; `FLUSHALL`/`FLUSHDB` from application code.
- Cache and lock keys in one instance with `allkeys-*` eviction: locks and idempotency records get
  evicted under memory pressure.
- Any server other than Valkey: Redis 7.4+ and 8 are not permissive, and Azure Managed Redis runs Redis.

## Related skills

- `entity-framework-core`: concurrency tokens (`rowversion`, `xmin`), unique indexes, transactions.
- `csharp-result-pattern`: `Error`, `Result`; claims return `Conflict` errors with metadata.
- `dotnet-input-validation`: cache keys from validated input (`CacheKeyBuilder`), cache risks.
- `dotnet-problem-details`: 409/422 responses for claims and idempotency conflicts.
- `dotnet-owasp-security`: secrets, TLS, least privilege, logging.
- `csharp-design-patterns`: outbox, decorators, license policy (`check-licenses.sh`).
- `dotnet-opentelemetry`: tracing Redis commands and carrying `traceparent` in Streams jobs and Pub/Sub commands (the
  cache invalidation broadcasts are deliberately untraced).
- `dotnet-server-sent-events`: a Valkey stream as the backplane of server-sent events across instances.
- `dotnet-auth0`: user data that must be fresher than the access token, cached briefly instead of calling the
  Auth0 Management API per request; key segments use the internal user id or a hash of `sub`
  (`CacheKeyBuilder.AppendHashed` of `dotnet-input-validation`): `auth0|…` is not a valid key segment.
- `dotnet-resilience`: Valkey outages (the cache connection fails fast and `HybridCache` falls back to the data source;
  locks, claims and idempotency records fail closed), retries of idempotent commands, worker backoff.
- `dotnet-clean-architecture`: the Valkey building block of a modular monolith and the `IIdempotencyStore` adapter.

## References

- [references/server-and-licensing.md](references/server-and-licensing.md) — Valkey, managed Valkey services, Redis licenses and versions.
- [references/connection-and-keys.md](references/connection-and-keys.md) — connection, configuration, key naming, eviction, security.
- [references/caching.md](references/caching.md) — HybridCache with Redis, TTLs, stampedes, tags, cross-instance invalidation.
- [references/cache-database-consistency.md](references/cache-database-consistency.md) — write paths, races, versioned keys, outbox and CDC.
- [references/distributed-locks.md](references/distributed-locks.md) — single-instance locks, leases, fencing tokens, Redlock, database locks.
- [references/resource-claims.md](references/resource-claims.md) — per-user claims with the database as arbiter.
- [references/duplicate-processing.md](references/duplicate-processing.md) — idempotency keys, Streams, database queues, scheduled jobs.
- [references/testing.md](references/testing.md) — integration tests against Valkey with Testcontainers and Docker.
- [references/libraries.md](references/libraries.md) — packages and servers with verified licenses.
- [references/sources.md](references/sources.md) — documentation consulted and facts verified by running code.

## Scripts and assets

- `bash ${CLAUDE_SKILL_DIR}/scripts/audit-redis.sh [path ...] [--strict]` — heuristic audit (RD001-RD010).
- `bash ${CLAUDE_SKILL_DIR}/scripts/install-redis-patterns.sh <destination> <namespace> <results-namespace> [--tests] [--force]` —
  copies the reusable code; `<results-namespace>` is where the Result pattern code of the `csharp-result-pattern` skill lives.
- [assets/code](assets/code) — `RedisKeyspace`, `AddRedisPatterns`, `HybridCacheInvalidationBus`, `RedisDistributedLock`,
  `RedisResourceClaims`, `RedisIdempotencyStore`.
- [assets/tests](assets/tests) — xUnit v3 integration tests against Valkey (Testcontainers, Docker).
