# Caches and Valkey

## Contents
- [What an outage looks like](#what-an-outage-looks-like)
- [A fail-fast cache connection](#a-fail-fast-cache-connection)
- [HybridCache as the fallback](#hybridcache-as-the-fallback)
- [Protecting the database when the cache is gone](#protecting-the-database-when-the-cache-is-gone)
- [Locks, claims and idempotency records](#locks-claims-and-idempotency-records)
- [Commands with a pipeline](#commands-with-a-pipeline)

The connection, keys and patterns are in `dotnet-redis-patterns`; this reference covers what happens when the server is
slow or down. Valkey is the server (BSD-3-Clause), self-hosted or managed.

## What an outage looks like

StackExchange.Redis 3.5.0 defaults (verified): `abortConnect=true` (the kit of `dotnet-redis-patterns` sets `false`),
`connectTimeout` 5000 ms, `syncTimeout` and `asyncTimeout` 5000 ms, `connectRetry` 3, `keepAlive` 60 s,
`ReconnectRetryPolicy` exponential, `BacklogPolicy.Default`.

- The multiplexer reconnects in the background by itself; **commands are not retried**.
- With `BacklogPolicy.Default`, commands issued while disconnected wait in a backlog until the connection returns or the
  command timeout elapses.
- Measured with `HybridCache` over a server that refuses connections: every cache miss waited about 6 s (5 s command
  timeout plus the connect attempt) before the value factory ran; with `BacklogPolicy.FailFast`, 0–1 ms after the
  first call. A server that accepts and never answers behaved the same way.

A cache that adds seconds to every request while it is down turns a cache outage into an application outage.

## A fail-fast cache connection

```csharp
ConfigurationOptions cacheOptions = ConfigurationOptions.Parse(builder.Configuration.GetConnectionString("Cache")!);
cacheOptions.AbortOnConnectFail = false;           // start and reconnect while the server is down
cacheOptions.BacklogPolicy = BacklogPolicy.FailFast; // while disconnected, fail at once instead of queuing
cacheOptions.ConnectTimeout = 2000;
cacheOptions.AsyncTimeout = 1000;                  // a cache next to the service answers in milliseconds

builder.Services.AddStackExchangeRedisCache(options => options.ConfigurationOptions = cacheOptions);
builder.Services.AddHybridCache();
```

- `AddRedisPatterns` of `dotnet-redis-patterns` already gives the cache connection `BacklogPolicy.FailFast`.
- Fail fast applies to the cache only: commands of locks, claims and streams may keep the default backlog, which
  rides over a reconnection of a second or two.
- `asyncTimeout` is evaluated by the heartbeat (every second by default), so a 50 ms timeout is noticed after up to
  about a second; lowering `HeartbeatInterval` costs work on every heartbeat.
- Keep `keepAlive` below the idle timeout of load balancers and cloud gateways on the path.

## HybridCache as the fallback

Verified with `Microsoft.Extensions.Caching.Hybrid` 10.11.1: when the distributed level fails, `GetOrCreateAsync`
logs it (`CacheBackendReadFailure`, event 6; `CacheBackendWriteFailure`, event 7) and returns the value from the factory; the call does not throw.

- The in-memory level keeps serving entries the instance already has (`LocalCacheExpiration`), so a short outage is
  mostly invisible.
- `HybridCache` itself does not tell other instances about removals; the `HybridCacheInvalidationBus` of
  `dotnet-redis-patterns` publishes them through Valkey, and they are lost while it is down: other instances keep their
  memory copy until `LocalCacheExpiration`. Keep it short (seconds) for data that must converge quickly.
- Values written while the server is down are not stored remotely; nothing needs repair when it returns, entries are
  simply recomputed.

## Protecting the database when the cache is gone

Every miss now reaches the database. `HybridCache` already runs one factory per key per instance (stampede
protection), but distinct keys and many instances still multiply the load.

- Size the database for the uncached read load of the critical paths, or bound it: a concurrency limit on the
  expensive factories (a `SemaphoreSlim` or a dependency pipeline with a rate limiter), returning 503 when it is full.
- Optional cached data (recommendations, counters) can return a default instead of querying the database during the
  outage: decide per cache whether it is essential.
- Alert on the cache's failure logs and on the hit ratio, not only on the cache server's health.

## Locks, claims and idempotency records

These protect correctness, so they **fail closed**: when Valkey is unavailable, do not proceed as if the lock were
acquired or the request were new.

| Feature | When Valkey is down | Why |
|---|---|---|
| Distributed lock | Do not run the protected work; retry later (worker backoff) | Two instances could run it at once |
| Resource claim | Refuse the edit with 503 | Two users could edit the same record |
| Idempotency record of an incoming request | 503 with `Retry-After`, unless the database also enforces the key (unique index) | A duplicate could be applied |
| Rate-limit counters kept in Valkey | Decide per endpoint: fail open for reads, fail closed for costly writes | Availability versus abuse |

- Fencing tokens checked by the database (`dotnet-redis-patterns`) keep correctness even if a lock is lost during a
  failover.
- The database's unique constraint (`ProcessedOperation`, client-chosen keys) is the last line of defense against
  duplicates; Valkey only makes duplicates cheaper to detect.

## Commands with a pipeline

Commands are not retried by the client. For idempotent commands that must ride over short failures:

```csharp
builder.Services.AddDependencyResiliencePipeline("valkey", builder.Configuration.GetSection("Dependencies:Valkey"),
    exception => exception is RedisConnectionException or RedisTimeoutException || TransientFailures.IsNetworkFailure(exception));
```

- Retry reads, `SET` with a value, `DEL`, `EXPIRE`; do not retry `INCR`, `LPUSH`, `XADD` without a stream id or a
  script that is not idempotent: a timeout does not mean the command did not run.
- Use attempt timeouts of the order of the command timeout; the circuit breaker stops calls during an outage so
  requests do not each wait for the timeout.
