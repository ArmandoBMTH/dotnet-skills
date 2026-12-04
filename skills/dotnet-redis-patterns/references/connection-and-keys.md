# Connection, keys and operations

## Contents
- [One shared connection](#one-shared-connection)
- [Configuration](#configuration)
- [Async only](#async-only)
- [Key naming](#key-naming)
- [Eviction](#eviction)
- [Persistence of coordination data](#persistence-of-coordination-data)
- [Cluster mode](#cluster-mode)
- [Security](#security)
- [Observability](#observability)
- [Commands to avoid](#commands-to-avoid)

## One shared connection

`ConnectionMultiplexer` is thread-safe, multiplexes every command over a few sockets and pipelines
async calls. Create **one** per application (a singleton) and reuse it:

```csharp
builder.Services.AddRedisPatterns(
    builder.Configuration.GetConnectionString("Redis")!,
    keyPrefix: "orders-api",
    cacheConfiguration: builder.Configuration.GetConnectionString("RedisCache"));
```

`Redis` is the coordination instance (`noeviction`); `RedisCache` is the cache instance (`allkeys-lru`), see
[Eviction](#eviction). Without `cacheConfiguration` the cache uses the coordination instance, which suits only
development and tests.

`AddRedisPatterns` (in `assets/code`) registers:

- one `IConnectionMultiplexer` singleton (`abortConnect=false`); resolving it waits up to
  `connectTimeout` for the first attempt, then the application continues and reconnects;
- `HybridCache` with Redis as the distributed level, on its own connection to the cache instance (or, without one,
  built from the same settings) with `BacklogPolicy.FailFast`, with keys under `{prefix}:cache:`;
- `HybridCacheInvalidationBus`, `RedisDistributedLock`, `RedisResourceClaims` and
  `RedisIdempotencyStore`.

The cache does not reuse the singleton through `RedisCacheOptions.ConnectionMultiplexerFactory`:
with that option set, consumers received **different** `HybridCache` instances and missed each
other's tag invalidations (verified with 10.0.15 and HybridCache 10.11.1).

## Configuration

| Setting | Value | Why |
|---|---|---|
| `abortConnect` | `false` | The application starts and reconnects while the server is unavailable (Azure and AWS guidance) |
| `ssl` | `true` outside a private network | Credentials and data travel in clear text otherwise |
| `user` / `password` | From the secret store | An ACL user with only the commands and key patterns the application needs |
| `connectTimeout`, `syncTimeout`, `asyncTimeout` | Defaults 5,000 ms; lower when the server is close | A hung server must fail fast |
| `protocol` | `resp3` only after testing | RESP3 can change the shape of script and ad-hoc command results |
| `allowAdmin` | `false` (default) | Admin commands (`FLUSHALL`, `CONFIG`) do not belong in application code |

```json
{
  "ConnectionStrings": {
    "Redis": "cache.internal.example:6380,ssl=true,abortConnect=false,user=orders-api,password=<from secret store>"
  }
}
```

- Retries: StackExchange.Redis reconnects by itself; for commands, retry with exponential backoff
  and jitter only when the operation is idempotent.
- Outages: with the default backlog, every cache miss waited about the command timeout while the
  server was down; the cache connection therefore fails fast (`BacklogPolicy.FailFast`) and
  `HybridCache` falls back to the data source. Locks, claims and idempotency records keep the
  default and fail closed (`dotnet-resilience`, caches and Valkey).
- Keep-alive below any idle timeout of the network path (load balancers, cloud gateways).

## Async only

- Use the `*Async` methods; synchronous calls block thread-pool threads for the network round trip.
- Never `.Result` or `.Wait()` on a Redis task.
- Pipeline independent commands by starting several tasks and awaiting them together, or use a Lua
  script when they must be atomic.
- Keep Pub/Sub handlers short; move work that awaits Redis to the thread pool
  (`HybridCacheInvalidationBus` does).

## Key naming

`RedisKeyspace` builds every key from the application prefix and validated segments:

| Purpose | Key | Lifetime |
|---|---|---|
| Cache entry | `orders-api:cache:catalog:v1:product:42` (the `orders-api:cache:` prefix comes from `RedisCacheOptions.InstanceName`) | TTL with jitter |
| Lock | `orders-api:lock:{report:42}` | Lease (seconds), renewed while working |
| Fencing counter | `orders-api:fence:{report:42}` | No TTL: it must keep increasing |
| User claim | `orders-api:claim:order:42` | Claim duration (minutes), renewed by heartbeat |
| Idempotency record | `orders-api:idempotency:create-payment:{key}` | Processing timeout, then retention (hours) |
| Server-sent event stream (`dotnet-server-sent-events`) | `orders-api:sse:orders` (channel `orders-api:sse:orders:notify`) | No TTL: bounded by `MAXLEN`, on the `noeviction` instance |

- Colon-separated namespaces; short, readable segments; no free text (hash it,
  `CacheKeyBuilder.AppendKeyedHash` of the `dotnet-input-validation` skill).
- One prefix per application and environment when they share a server.
- Every key except fencing counters has a TTL. Streams are the other exception (the `dotnet-server-sent-events`
  backplane, job and message queues): bounded by `MAXLEN`, on the `noeviction` instance.

## Eviction

| Data | Suitable `maxmemory-policy` | Risk with the wrong policy |
|---|---|---|
| Cache only | `allkeys-lru` or `allkeys-lfu` | With `noeviction`, writes fail when memory is full |
| Locks, claims, idempotency, fencing counters, event streams | `noeviction` on a separate instance | With any eviction policy, a lock, claim or idempotency record (all of them have TTLs) can be evicted and a duplicate runs |
| Both in one instance | Not recommended: `volatile-*` still evicts locks and claims, because they have TTLs | Use two instances |

Use two instances (or two managed caches): one for the cache with `allkeys-lru`, one for
coordination with `noeviction`, sized so that it never fills.

## Persistence of coordination data

Locks, claims, idempotency records and fencing counters lose meaning if the server restarts empty or
fails over to a replica that had not received them (replication is asynchronous):

- Coordination instance: append-only file with `appendfsync always` for the strongest durability, or
  `everysec` accepting up to about one second of lost records after a crash.
- A restart or failover can still free a lock early: that is why correctness relies on fencing tokens
  and database checks, not on the lock.
- The cache instance needs no persistence: an empty cache only costs database reads.

## Cluster mode

In Redis Cluster (and clustered managed services), keys are spread over hash slots, and a script or
transaction can only touch keys of one slot.

- `RedisKeyspace.Lock` and `Fence` put the resource in a hash tag (`{report:42}`), so the acquire
  script updates both keys in one slot.
- Claims and idempotency scripts use a single key.
- Pub/Sub works in cluster mode (`PUBLISH` reaches subscribers on every node); sharded Pub/Sub is a
  different feature this skill does not use.

## Security

- Network: only the application's subnets reach the port; TLS in transit.
- ACLs (Valkey): one user per application, restricted to its key prefix
  (`~orders-api:*`), to its Pub/Sub channels (`&orders-api:*`; since Redis 7 new users get no channel
  access by default, which would silently stop the invalidation bus) and without dangerous commands
  (`-@dangerous`). `rename-command` is deprecated.
- Never expose Redis to the internet; protected mode is a last resort, not a control.
- Do not store secrets or personal data in clear text in Redis; keys are visible to anyone with
  `SCAN` access.

## Observability

The assets log the events an operator needs; add metrics where they matter:

| Event | Where | Why |
|---|---|---|
| Lock renewal failed, lock lost | `RedisDistributedLock` (warning, with key and fencing token) | Duplicate work or superseded writes follow |
| Invalidation message failed, subscription retrying | `HybridCacheInvalidationBus` (warning) | Instances may serve stale data |
| Claim conflicts, idempotency `InProgress`/`KeyReused`/late completion | Your endpoints (information) | Users blocked or clients retrying wrongly |
| Connection failures and timeouts | StackExchange.Redis `ConnectionFailed`/`ConnectionRestored` events, its OpenTelemetry instrumentation | Latency and outages |
| Cache hit ratio | `HybridCache` metrics or your own counters | Whether the cache helps |

## Commands to avoid

| Command | Why | Instead |
|---|---|---|
| `KEYS pattern` | Blocks the server while it walks the whole keyspace | `SCAN` (StackExchange.Redis `KeysAsync` uses it) only in tooling, never per request |
| `FLUSHALL`, `FLUSHDB` | Deletes every key, including locks | Tag or prefix invalidation; administrative tooling only |
| `DEL` on a lock or claim | Deletes another owner's lock after expiry | `LockReleaseAsync`, Lua compare-and-delete |
| `SET ... NX` without `PX`/`EX` | A crashed owner keeps it forever | `LockTakeAsync` or `SET NX PX` |
| Long Lua scripts | The server runs scripts atomically and blocks everything else | Short scripts that touch few keys |
