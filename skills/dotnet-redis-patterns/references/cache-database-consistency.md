# Keeping the cache consistent with the database

The database is the source of truth. The cache is a copy that may be stale for a bounded time; the
design decides that bound and keeps every decision on fresh data.

## Contents
- [The write path](#the-write-path)
- [The remaining race](#the-remaining-race)
- [Versioned keys](#versioned-keys)
- [Invalidation that cannot be lost](#invalidation-that-cannot-be-lost)
- [Decisions on fresh data](#decisions-on-fresh-data)
- [Anti-patterns](#anti-patterns)

## The write path

```text
1. Validate and authorize
2. Write to the database (with the concurrency token)  ──► commit
3. Invalidate the cache keys and tags (every instance)
4. Respond
```

```csharp
public async Task<Result> RenameAsync(Guid productId, string name, byte[] version, CancellationToken cancellationToken)
{
    int updated = await dbContext.Products
        .Where(product => product.Id == productId && product.Version == version)
        .ExecuteUpdateAsync(setters => setters.SetProperty(product => product.Name, name), cancellationToken);
    if (updated == 0)
    {
        return ProductErrors.ConcurrencyConflict;
    }

    // Only after the change is durable: an invalidation before the commit lets a reader cache the old row again.
    await invalidationBus.InvalidateKeyAsync($"catalog:v1:product:{productId:N}", cancellationToken);
    return Result.Success();
}
```

- **Database first, then invalidate** (Azure Cache-Aside pattern). Deleting the key first lets a
  concurrent reader repopulate it with the old row before the commit.
- **Invalidate, do not update**: writing the new value into the cache from the write path races with
  readers and with other writers; deleting lets the next read load the committed state.
- Inside a transaction, invalidate after `CommitAsync` (or in an `ISaveChangesInterceptor` /
  `IDbTransactionInterceptor` callback that runs after the commit), never before.

## The remaining race

Even with "commit, then invalidate":

```text
Reader R: cache miss → reads row v1 from the database (slow)
Writer W: commits v2 → invalidates the key
Reader R: stores v1 in the cache   ← stale until expiry
```

Mitigations, from simplest:

1. **TTL as the bound**: every entry expires; the window is at most `Expiration` (and
   `LocalCacheExpiration` for L1).
2. **Versioned keys**: include the row version in the key or in the value and compare (below).
3. **Short-lived negative window**: some systems delete again a few hundred milliseconds after the
   write ("delayed double delete"). It is a community technique, not a documented standard; prefer
   versioning or short TTLs.

## Versioned keys

Put a version that changes on every write into the cached value and compare when it matters:

- **Value carries the version**: the DTO includes the concurrency token (`rowversion` in SQL Server,
  `xmin` in PostgreSQL). A write sent with an old version fails in the database (409), so a stale
  read cannot overwrite newer data.
- **Key carries a generation**: for aggregates read often and written rarely, keep a small
  generation counter (`INCR orders-api:gen:catalog`) and include it in the keys
  (`catalog:v{generation}:...`); a write increments the generation, and old keys simply expire.

## Invalidation that cannot be lost

An invalidation after the commit can fail (process crash, Redis down). Choose by how much staleness
is acceptable:

| Requirement | Mechanism |
|---|---|
| Seconds of staleness after a rare failure are acceptable | Invalidate after commit + TTL |
| Every committed change must eventually invalidate | Transactional outbox: write an "invalidate product 42" message in the same transaction; a background worker publishes it and retries until it succeeds (the `csharp-design-patterns` skill, outbox) |
| Changes also happen outside the application (other systems, scripts) | Change data capture from the database log (for example Debezium), consumed idempotently, plus TTL |

Invalidation messages are idempotent by nature (deleting twice is harmless), so at-least-once
delivery is enough.

## Decisions on fresh data

The cache may be used to **display**; decisions read the database:

- Stock, balances, limits, permissions, prices at checkout: read with the database transaction that
  writes, or enforce in the `UPDATE` (`WHERE stock >= @quantity`).
- Authorization decisions: never on cached permissions older than the session policy allows.
- After a user's own write, show their write (read-your-writes): return the updated DTO from the
  write, or skip the cache for that user's next read.

## Anti-patterns

| Anti-pattern | Consequence |
|---|---|
| Update the cache, then the database | A failed or rolled-back write leaves the cache with data that never existed |
| Delete the key, then write the database | A reader repopulates the old row between the delete and the commit |
| Write-behind (cache first, database later) for business data | Data loss if the cache fails before the flush |
| No TTL on cached database data | A single lost invalidation keeps stale data forever |
| Caching inside a transaction | The cache holds data of a transaction that rolled back |
| One instance's `RemoveAsync` assumed to clear all instances | Other instances serve their L1 copy (see [caching.md](caching.md#invalidation-across-instances)) |
