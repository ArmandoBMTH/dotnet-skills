# Scaling out to several instances

Each instance holds its own connections. An event produced on instance A must reach the clients connected to B, and a
client that reconnects to B with an identifier issued by A must resume without a gap.

## Contents
- [Options](#options)
- [The Valkey stream backplane](#the-valkey-stream-backplane)
- [Registration](#registration)
- [Keys, eviction and permissions](#keys-eviction-and-permissions)
- [Sizing](#sizing)
- [Deployments and reconnection storms](#deployments-and-reconnection-storms)

## Options

| Option | Delivery to every instance | Replay after reconnecting to another instance | Verdict |
|---|---|---|---|
| Single instance | — | Yes (in-memory window) | Fine until you scale out |
| Sticky sessions only | No (events produced elsewhere are missed) | Only if the client returns to the same instance | Not enough |
| Valkey Pub/Sub carrying the events | At most once; lost while an instance is disconnected | No shared identifiers, no ordered log | Not enough for state changes |
| **Valkey stream + Pub/Sub wake-up** (`ValkeySseBackplane`) | Every instance reads the same ordered log | Yes: identifiers are the stream entry identifiers, the same on every instance | **Kit default** |
| A message broker with a log (for example a Kafka-compatible log) | Yes | Yes, with offsets as identifiers | When the organization already runs one |

Valkey is the only Redis-compatible server under this skill set's license policy (the `dotnet-redis-patterns` skill).

## The Valkey stream backplane

```text
PublishAsync → XADD key MAXLEN ~ N * t type d data a audience → PUBLISH channel ""
every instance: wake-up (or poll) → XINFO STREAM key (removed entries?) → XRANGE key (lastId + COUNT batch → hub
```

- The stream is the ordered log and assigns the identifiers (`1767225600000-0`), which are valid SSE identifiers and
  pass `LastEventId` validation. A client can reconnect to any instance with them.
- Pub/Sub only wakes the readers: a lost notification (Pub/Sub is at most once) delays delivery until the next poll
  (`PollInterval`, 2 s), never loses an event.
- Each instance reads after its last identifier with an exclusive range, in batches, so ordering is the stream's
  ordering on every instance, whatever the timing of notifications.
- **Start**: an instance loads the last `BackfillCount` entries into its hub with `Preload`, which fills the replay
  window without delivering them to clients already connected (they are not new). The backplane is an `IHealthCheck`
  that reports unhealthy until this first read succeeds; use it as a readiness check.
- **Lagging instance**: a client may reconnect to an instance that has not yet read the event the client last saw.
  `AddValkeySseBackplane` sets `SseEventHubOptions.IsAfter` to the order of stream identifiers, so that client skips the
  events it already has instead of receiving `reset`.
- **Removed entries**: before each read, `XINFO STREAM` reports the newest entry removed by trimming or deletion
  (`max-deleted-entry-id`), and a missing key means it was deleted or evicted. If entries this instance never read were
  removed, it calls `hub.Invalidate()`: every client of that instance reconnects and receives `reset`, and reloads
  its state, instead of replaying across a silent gap.
- **Outages**: Valkey errors and timeouts (`RedisException`, and `RedisTimeoutException`, which derives from
  `TimeoutException`) are retried with backoff; the subscription is retried as well, so an outage at startup does not
  stop the application. Invalid entries are logged and skipped.
- Publish only through `PublishAsync` when the backplane is used; publishing directly to a hub would create identifiers
  that other instances do not know.
- `PublishAsync` is a network call after the database commit: if it fails, that notification is lost and clients see
  the change on their next reload. When that is not acceptable, publish from an Outbox (`csharp-design-patterns`).
- Entries read back are untrusted: data larger than `MaxEventBytes` (64 KiB) is logged and skipped
  (`dotnet-input-validation`, values read from a cache).
- StackExchange.Redis does not support blocking commands (`XREAD BLOCK`) on the shared multiplexer; the wake-up plus
  `XRANGE` design avoids them.

## Registration

```csharp
// One shared connection with abortConnect=false. AddRedisPatterns (dotnet-redis-patterns) also registers HybridCache and
// its packages; a project that needs only the backplane registers IConnectionMultiplexer with abortConnect=false itself.
// The backplane stream lives on the coordination instance (noeviction); the cache gets its own instance.
builder.Services.AddRedisPatterns(
    builder.Configuration.GetConnectionString("Redis")!,
    keyPrefix: "orders-api",
    cacheConfiguration: builder.Configuration.GetConnectionString("RedisCache"));
RedisKeyspace keyspace = new("orders-api");

builder.Services.AddServerSentEvents();
builder.Services.AddSseEventHub("orders", options => options.ReplayCapacity = 2048);
builder.Services.AddValkeySseBackplane("orders", options =>
{
    options.StreamKey = keyspace.Build("sse", "orders");                   // orders-api:sse:orders
    options.NotificationChannel = keyspace.Build("sse", "orders", "notify");
    options.MaxStreamLength = 20_000;
    options.BackfillCount = 2048;
});
builder.Services.AddHealthChecks().Add(new HealthCheckRegistration(
    "sse-orders", provider => provider.GetRequiredKeyedService<ValkeySseBackplane>("orders"), HealthStatus.Unhealthy, ["ready"]));

// Publishers, after commit:
string id = await backplane.PublishAsync("order-status-changed", data, audience: ownerId, cancellationToken);
```

Inject the publisher with `[FromKeyedServices("orders")] ValkeySseBackplane backplane`, and map the readiness endpoint
with the `ready` tag (`app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous()`;
probes and paths as in `dotnet-resilience`).
Readiness stays healthy during later Valkey outages on purpose: failing every instance at once would take the API down.

## Keys, eviction and permissions

- The stream key is an exception to the "every key has a TTL" rule of the `dotnet-redis-patterns` skill: it has no TTL
  and is bounded by `MAXLEN` instead.
- Place it on the **coordination** instance with `noeviction`, not on a cache instance with `allkeys-lru`: an evicted
  stream key makes every instance invalidate its hub and every client reload.
- ACL: the application user keeps the key and channel patterns of the `dotnet-redis-patterns` skill (`~orders-api:*`,
  `&orders-api:*`, `-@dangerous`); the backplane needs `XADD`, `XRANGE`, `XREVRANGE`, `XINFO`, `PUBLISH`, `SUBSCRIBE`
  and `UNSUBSCRIBE` on them, in addition to what the connection itself uses.
- Payloads stay in Valkey memory for the life of the stream entries: keep them small and free of secrets; use TLS.

## Sizing

- `MaxStreamLength` (approximate trimming) ≥ the hub's `ReplayCapacity`, and large enough to cover the longest time an
  instance may be unable to read; beyond it the instance invalidates its hub and its clients reload.
- `BackfillCount` ≈ `ReplayCapacity`.
- One key per stream lives in one cluster slot; very high publish rates belong in several streams (by tenant or event
  family), each with its own hub.
- Each instance sends `XINFO STREAM` and `XRANGE` per wake-up and per poll: with many instances, prefer a longer
  `PollInterval` (notifications keep latency low).

## Deployments and reconnection storms

When an instance stops, all its clients reconnect within their `retry` delay. The kit spreads that delay
(`ReconnectionDelay` 3 s + up to 5 s of jitter) and the maximum lifetime keeps long-lived clients rebalancing. During a
rolling deployment, stop instances one at a time and let readiness probes route new streams to the running ones.
