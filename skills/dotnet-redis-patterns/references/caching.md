# Caching with HybridCache and Redis

## Contents
- [Two levels](#two-levels)
- [Cache-aside read path](#cache-aside-read-path)
- [Lifetimes and jitter](#lifetimes-and-jitter)
- [Stampedes](#stampedes)
- [Tags](#tags)
- [Invalidation across instances](#invalidation-across-instances)
- [What to cache](#what-to-cache)
- [Verified behavior](#verified-behavior)

## Two levels

`HybridCache` (`Microsoft.Extensions.Caching.Hybrid` 10.x, MIT) keeps:

- **L1**: memory of each instance (fast, private, lost on restart);
- **L2**: any registered `IDistributedCache`; with `AddStackExchangeRedisCache` it is Redis, shared by
  every instance.

A read checks L1, then L2, then runs the factory (the database query) and stores the result in both.

## Cache-aside read path

```csharp
public sealed class ProductReader(HybridCache cache, CatalogDbContext dbContext)
{
    private static readonly HybridCacheEntryOptions s_readOnly = new() { Flags = HybridCacheEntryFlags.DisableUnderlyingData };

    private static readonly HybridCacheEntryOptions s_entryOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(10),
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
    };

    public async Task<ProductDto?> GetAsync(Guid productId, CancellationToken cancellationToken)
    {
        // Area and version first, then validated identifiers (the dotnet-input-validation key rules).
        string key = $"catalog:v1:product:{productId:N}";
        ProductDto? cached = await cache.GetOrCreateAsync<ProductDto?>(
            key,
            static _ => ValueTask.FromResult<ProductDto?>(null),
            s_readOnly,
            cancellationToken: cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        ProductDto? product = await dbContext.Products
            .AsNoTracking()
            .Where(item => item.Id == productId)
            .Select(item => new ProductDto(item.Id, item.Name, item.Price, item.Version))
            .FirstOrDefaultAsync(cancellationToken);
        if (product is not null)
        {
            // Only found values are cached: misses for client-supplied identifiers would fill the cache.
            await cache.SetAsync(key, product, s_entryOptions, tags: ["products"], cancellationToken: cancellationToken);
        }

        return product;
    }
}
```

- Cache DTO projections, never tracked EF entities.
- The key starts with the area and a version and continues with validated identifiers (`Guid`),
  never raw input.
- Misses are not cached: the identifier comes from the client (see the negative caching rules of
  the `dotnet-input-validation` skill). When identifiers come from the server, the simpler
  `GetOrCreateAsync` with the query as factory is fine and adds stampede protection.

## Lifetimes and jitter

| Setting | Guidance |
|---|---|
| `Expiration` (L2) | Minutes to hours, by how stale the data may be; it is the safety net when an invalidation is lost |
| `LocalCacheExpiration` (L1) | Seconds to a minute for data that changes: other instances keep their L1 copy until it expires |
| Jitter | Spread expirations (for example ±10%) so that keys created together do not expire together |

`HybridCacheEntryOptions` has no jitter setting; vary `Expiration` per entry when many keys are
created at once (a cache warm-up), or rely on the natural spread of access times.

## Stampedes

- HybridCache runs the factory **once per key per instance**: concurrent callers in the same process
  wait for the same result.
- It does not coordinate across instances: with N instances, a cold key can hit the database N times.
  That is usually acceptable; when it is not (a very expensive query), protect the factory with a
  short distributed lock (`RedisDistributedLock` with a small wait) or pre-warm the key.

## Tags

- `tags: ["products"]` on write, `RemoveByTagAsync("products")` to invalidate them all **in this
  instance**.
- Tag invalidation is **logical**: HybridCache records "ignore entries of this tag created before now"
  (a key `{instance}__MSFT_HCT__{tag}` in Redis); the old values stay until they expire.
- `"*"` invalidates everything; patterns such as `product*` are not supported.

## Invalidation across instances

HybridCache in .NET 10 has **no backplane** (verified):

- `RemoveAsync(key)` clears Redis and the memory of the calling instance; the other instances keep
  serving their in-memory copy until `LocalCacheExpiration`.
- `RemoveByTagAsync(tag)` is logical and per instance: the calling instance ignores older entries of
  the tag, but another instance keeps accepting them, from its memory **and from Redis**, until each
  entry's `Expiration`. Without broadcasting, the staleness bound for tagged data is the L2
  `Expiration`, not `LocalCacheExpiration`.

Three options:

| Option | When |
|---|---|
| `HybridCacheInvalidationBus` (`assets/code`): removes locally and publishes the invalidation on a Redis Pub/Sub channel; every instance removes its own copy | Default for this skill; small and dependency-free |
| FusionCache (MIT) with its Redis backplane, exposed as `HybridCache` (`.AsHybridCache()`) | You also want fail-safe, soft timeouts and eager refresh |
| No L1 for that data (`HybridCacheEntryFlags.DisableLocalCache`) or a very short `LocalCacheExpiration` | Data where seconds of staleness are not acceptable |

```csharp
// After the database commit, in the instance that changed the data:
await invalidationBus.InvalidateKeyAsync($"catalog:v1:product:{productId:N}", cancellationToken);
await invalidationBus.InvalidateTagAsync("products", cancellationToken);
```

- Pub/Sub is fire-and-forget (at most once): an instance that is disconnected at that moment misses
  the message. The safety nets are a short `LocalCacheExpiration` for keys and a short `Expiration`
  for tagged data.
- The bus validates every message (instance identifier, marker, length) and never applies the
  wildcard tag `*`, which would flush the whole shared cache; any client allowed to publish on the
  channel could otherwise send it.
- It subscribes in the background and retries, so the application starts while Redis is down;
  StackExchange.Redis restores the subscription after a reconnection.
- `AddRedisPatterns` defaults to `Expiration` 10 minutes and `LocalCacheExpiration` 30 seconds;
  change them with its `configureCache` argument.

## What to cache

| Data | Cache? |
|---|---|
| Reference data, catalogs, configuration from the database | Yes, long `Expiration`, tag per table |
| Read models of individual records | Yes, invalidated on every write |
| Per-user or permission-dependent data | Only with the user or role in the key |
| Data inside a transaction that may roll back | No: cache after commit |
| Balances, stock, anything a decision is based on | Read it from the database when deciding; the cache may only display it |
| Secrets, tokens | No |

## Verified behavior

With StackExchange.Redis 3.5.0, `Microsoft.Extensions.Caching.StackExchangeRedis`
10.0.15 and HybridCache 10.11.1:

| Case | Result |
|---|---|
| Instance A `RemoveAsync(key)`, instance B reads | B returns its old L1 value (also 31 seconds later) |
| Instance A `RemoveByTagAsync(tag)`, instance B reads | B returns the old value, also for entries it reads from Redis, until their `Expiration` |
| A message with the wildcard tag `*` or an invalid instance identifier is published on the channel | Ignored by the bus |
| `HybridCacheInvalidationBus.InvalidateKeyAsync` / `InvalidateTagAsync` in A, B reads | B returns the new value |
| `RedisCacheOptions.ConnectionMultiplexerFactory` set | Consumers of `HybridCache` received different instances; tag invalidations of one were not seen by another |
| Tag invalidation storage | Key `{InstanceName}__MSFT_HCT__{tag}` with a very long TTL |
