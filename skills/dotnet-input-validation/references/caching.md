# Validation and caching

For Redis itself (connection, consistency with the database, invalidation across instances, locks)
see the `dotnet-redis-patterns` skill. A cache is a trust boundary in both directions: what goes **in** decides what other requests
will receive, and what comes **out** of a distributed cache was written by another process,
possibly another version of the application.

## Contents
- [Risks](#risks)
- [Cache keys](#cache-keys)
- [What may be cached](#what-may-be-cached)
- [Reading values back](#reading-values-back)
- [Output caching](#output-caching)
- [Memory limits](#memory-limits)
- [Invalidation messages](#invalidation-messages)
- [Verified behavior](#verified-behavior)

## Risks

| Risk | Example | Control |
|---|---|---|
| Key injection / collision | `$"orders:{tenant}:{id}"` with `tenant = "a:orders:b"` reads another entry | `CacheKeyBuilder`: identifier segments of `[A-Za-z0-9._-]` only |
| Cross-tenant or cross-user leak | Key without the tenant; per-user data under a shared key | Tenant and, when the data depends on it, user or role in the key |
| Key explosion (denial of service) | Every random query string creates an entry and evicts useful ones | Keys only from validated, bounded values; free text hashed; output cache varies only by allowed parameters |
| Caching failures | A failed `Result`, an error page or an empty result for a mistyped id is served to everyone | Cache only successful values; no negative caching of client-supplied identifiers |
| Stale or incompatible shape | A new version reads an entry serialized by the previous one | Version segment in the key; treat deserialization errors as a miss |
| Personal data in keys | Email or search text visible in the cache server and its monitoring | `AppendKeyedHash` (HMAC with a secret key) for personal data; `AppendHashed` for other free text, because a plain digest of a short value can be reversed by hashing guesses |
| Silent bypass | A key longer than `MaximumKeyLength` is never cached; the factory runs on every call | Keep keys short; `CacheKeyBuilder` throws above 512 characters |

## Cache keys

Build keys only from values that were validated at the boundary:

```csharp
string key = new CacheKeyBuilder("orders", version: 2)
    .Append(tenantId)
    .Append(orderId)
    .Build();

// The search text is validated and normalized exactly as the query uses it; uiCulture comes from the
// allow-list of supported cultures (CultureInfo.InvariantCulture.Name is empty and would be rejected).
string normalizedSearch = TextRules.NormalizeText(query.Search) ?? string.Empty;
string searchKey = new CacheKeyBuilder("product-search", version: 1)
    .Append(tenantId)
    .Append(uiCulture)
    .Append(query.Page)
    .AppendHashed(normalizedSearch)
    .Build();
```

- **Area + version first.** Increase the version when the cached type changes shape, so that old
  entries are not read by new code.
- **Every input that changes the result is in the key**: tenant, user or role when relevant,
  culture, page, filters. Missing one serves the wrong data; adding an irrelevant one only lowers
  the hit rate.
- **Identifiers** (`Guid`, numbers, validated codes) are appended as they are; anything else that
  is free text is normalized the same way the query normalizes it and then hashed. If the search is
  case-sensitive, do not lowercase the text for the key, or two different searches share an entry.
- **Personal data** (email, phone, document number) goes through `AppendKeyedHash` with a secret
  key from the secret store; invalid UTF-16 throws instead of being replaced, so two different
  inputs never share an entry.
- **Invalid segments throw**: if a value reaches the cache unvalidated, it is a bug to fix at the
  boundary, not a case to handle in the cache.
- Tags (`HybridCache` tags) follow the same rules as segments.

## What may be cached

| Value | Cache? |
|---|---|
| Successful result of a read (DTO projection) | Yes, with an expiration that matches how often it changes |
| `Result` failure (validation, conflict, forbidden) | **No**: it depends on the input or the caller |
| "Not found" for an identifier from the client | **No**: random identifiers would fill the cache (enumeration and memory exhaustion) |
| "Not found" for a closed, server-side set (a configuration key) | Only deliberately, with a short expiration |
| Per-user or permission-dependent data | Only with the user or role in the key, or not at all |
| Entities tracked by EF Core | No: cache DTOs |
| Secrets, tokens, personal data | Avoid; if unavoidable, short expiration and encryption at rest in the distributed cache |

`HybridCache.GetOrCreateAsync` stores whatever the factory returns, `null` included. To cache only
found values, read without the factory and write only on success:

```csharp
public sealed class ProductCatalog(HybridCache cache, ProductQueries queries)
{
    private static readonly HybridCacheEntryOptions s_readOnly = new()
    {
        Flags = HybridCacheEntryFlags.DisableUnderlyingData,
    };

    private static readonly HybridCacheEntryOptions s_entryOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(10),
        LocalCacheExpiration = TimeSpan.FromMinutes(1),
    };

    public async Task<Result<ProductDto>> GetAsync(string tenantId, Guid productId, CancellationToken cancellationToken)
    {
        string key = new CacheKeyBuilder("products", version: 1).Append(tenantId).Append(productId).Build();

        // DisableUnderlyingData: returns the cached value or null; the factory never runs.
        ProductDto? cached = await cache.GetOrCreateAsync<ProductDto?>(
            key,
            static _ => ValueTask.FromResult<ProductDto?>(null),
            s_readOnly,
            cancellationToken: cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        ProductDto? product = await queries.FindAsync(tenantId, productId, cancellationToken);
        if (product is null)
        {
            return ProductErrors.NotFound(productId);
        }

        await cache.SetAsync(key, product, s_entryOptions, cancellationToken: cancellationToken);
        return product;
    }
}
```

This gives up the stampede protection of `GetOrCreateAsync` for misses. When the identifiers come
from the server (not the client) and misses are rare, the plain `GetOrCreateAsync` is simpler.

## Reading values back

- With `HybridCache`, serialization is handled for you; keep the cached types simple DTOs and
  change the key version when they change.
- With `IDistributedCache` and your own serialization, treat the bytes as untrusted input:
  strict JSON options, a size check, and a deserialization failure is a **miss** (remove the entry
  and load from the source), never an exception for the user.
- When several services share a cache, the writer is another trust domain: validate the value
  with its validator after reading, or do not share the cache.
- Never deserialize cached data with polymorphic type information taken from the data itself
  (`TypeNameHandling` in Newtonsoft.Json, `BinaryFormatter`): see `dotnet-owasp-security`.

```csharp
public static async Task<T?> GetJsonAsync<T>(IDistributedCache cache, string key, JsonSerializerOptions options, int maxBytes, CancellationToken cancellationToken)
    where T : class
{
    byte[]? bytes = await cache.GetAsync(key, cancellationToken);
    if (bytes is null)
    {
        return null;
    }

    try
    {
        return bytes.Length <= maxBytes ? JsonSerializer.Deserialize<T>(bytes, options) : null;
    }
    catch (JsonException)
    {
        // A corrupt or outdated entry is a miss: remove it and let the caller load from the source.
        await cache.RemoveAsync(key, cancellationToken);
        return null;
    }
}
```

## Output caching

The default output caching policy caches only 200 responses to GET and HEAD requests, and does
not cache responses that set cookies or responses to authenticated requests. By default the key
includes the whole URL, query string included.

```csharp
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("catalog", policy => policy
        .Expire(TimeSpan.FromMinutes(5))
        .SetVaryByQuery("page", "pageSize", "sortBy")
        .SetVaryByRouteValue("category")
        .Tag("catalog"));
});

catalog.MapGet("/{category}", ListProductsAsync)
    .WithValidation<ListProductsQuery>()
    .CacheOutput("catalog");
```

- **Vary only by validated parameters.** With an explicit `SetVaryByQuery` list, other query keys
  do not create entries, so random parameters cannot flood the cache. The endpoint must then not
  read any parameter outside that list, or it would serve a response computed for different input.
- **Validate before caching**: the 400 of an invalid query is not a 200 and is not cached, but a
  lenient endpoint that answers 200 to garbage input would cache it.
- Never vary by headers that clients control freely (`User-Agent`, custom headers) and do not
  trust `Host` unless host filtering (`AllowedHosts`) is configured: the default key includes it.
- Do not enable caching of authenticated responses unless the key includes the user and the data
  is not sensitive.

## Memory limits

- `MemoryCache` without `SizeLimit` grows without bound. With `SizeLimit`, every entry must set
  `Size`, or `Set` throws `InvalidOperationException` (verified on .NET 10).
- `HybridCacheOptions.MaximumPayloadBytes` (1 MiB by default) and `MaximumKeyLength` (1,024 by
  default) protect the distributed cache; values or keys above them are logged as errors and not
  stored.
- `OutputCacheOptions.SizeLimit` and `MaximumBodySize` bound the output cache; keep large
  responses out of it.

## Invalidation messages

Messages that remove or refresh entries ("product 42 changed") are inbound messages: validate
them with the [event pipeline](event-messages.md#pipeline-of-a-consumer) before building the key
to remove. A forged invalidation can be used to flush the cache and overload the database.

## Verified behavior

Checked with `Microsoft.Extensions.Caching.Hybrid` 10.11.1 on .NET 10:

| Case | Behavior |
|---|---|
| Key longer than `MaximumKeyLength` | Error logged ("Cache key maximum length exceeded"); nothing cached; the factory runs on every call |
| Value larger than `MaximumPayloadBytes` | Error logged; not written to the distributed cache |
| `HybridCacheEntryFlags.DisableUnderlyingData` on a miss | Returns `default` without calling the factory |
| `GetOrCreateAsync` factory returns `null` | `null` is cached like any other value |
| `MemoryCache` with `SizeLimit` and an entry without `Size` | `InvalidOperationException` |
