# Balancing RAM and CPU

Almost every optimization moves cost from one resource to another. This guide helps you decide which
one to pay with depending on the context.

## Contents
- [Questions to ask first](#questions-to-ask-first)
- [Decision matrix](#decision-matrix)
- [Techniques that spend RAM to save CPU](#techniques-that-spend-ram-to-save-cpu)
- [Techniques that spend CPU to save RAM](#techniques-that-spend-cpu-to-save-ram)
- [Techniques that save both](#techniques-that-save-both)
- [Data layout and CPU cache](#data-layout-and-cpu-cache)
- [GC configuration](#gc-configuration)
- [Compilation and startup](#compilation-and-startup)

## Questions to ask first

1. Does the process run in a container with a memory limit? (the GC uses 75% of the limit by default)
2. What matters most: throughput, p99 latency or infrastructure cost?
3. Is the data read-only after startup or does it change constantly?
4. How many times is a computed result reused? (cache hit rate)
5. Are there many instances of the service? (RAM per replica gets multiplied)

## Decision matrix

| Situation | Prefer | Technique |
|---|---|---|
| The same expensive computation repeated with the same inputs | CPU (spend RAM) | Bounded memoization, `IMemoryCache`/`HybridCache` with expiration and a size limit |
| Reference data read millions of times | CPU (spend RAM at startup) | `FrozenDictionary`/`FrozenSet`, precomputed indexes |
| Container with little RAM, idle CPU | RAM (spend CPU) | Recompute, streaming, `GCConserveMemory`, compact structures |
| Processing files/collections larger than RAM | RAM | `IAsyncEnumerable<T>`, `PipeReader`, batch processing |
| Many temporary objects per request | Both | `Span<T>`, `stackalloc`, `ArrayPool<T>`, structs |
| p99 latency with GC pauses | Both | Reduce allocations before tuning the GC |
| Lookup in a large set of small integers | RAM | `BitArray` or bit masks instead of `HashSet<int>` |

## Techniques that spend RAM to save CPU

### Bounded memoization

```csharp
public sealed class RateCalculator(Func<int, decimal> expensiveRate)
{
    private readonly Dictionary<int, decimal> _cache = [];

    public decimal Rate(int productId)
    {
        ref decimal slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_cache, productId, out bool exists);
        if (!exists)
        {
            slot = expensiveRate(productId);
        }

        return slot;
    }
}
```

- Time: O(cost) the first time, O(1) afterward. RAM: O(distinct keys).
- **Risk**: unbounded growth = memory leak. In services, use `IMemoryCache` with
  `SizeLimit` and expiration, or `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`).
- `GetValueRefOrAddDefault` performs a single lookup; do not keep the `ref` after modifying the dictionary.
- The class is not thread-safe; for concurrent access use `ConcurrentDictionary.GetOrAdd`.

### Precompute read-only structures

`FrozenDictionary` takes longer to build than a `Dictionary`, but reads are
faster. Worth it when the number of reads far exceeds the number of builds.

```csharp
private static readonly FrozenDictionary<string, PricingRule> s_rules =
    LoadRules().ToFrozenDictionary(r => r.Code, StringComparer.Ordinal);
```

### Secondary indexes

Keeping a `Dictionary<string, List<Order>>` per customer in addition to the main list
turns O(n) queries into O(1) at the cost of O(n) RAM and of keeping both in sync.

## Techniques that spend CPU to save RAM

- **Streaming instead of materializing**: `IEnumerable<T>`/`IAsyncEnumerable<T>` with `yield`
  processes one element at a time → O(1) RAM instead of O(n), at the cost of not being able to iterate twice.
- **Recompute** cheap derived values instead of storing them in every object.
- **Sort in place** (`Array.Sort`, `Span<T>.Sort`): O(n log n) time, O(log n) space,
  versus `OrderBy`, which makes an O(n) copy.
- **Compression** (`BrotliEncoder`, `ZLibStream`) for cold data in memory or in a distributed cache.
- **Smaller types**: `int` instead of `long`, `Half`/`float` where precision allows it,
  `byte` for enums with few values. Reduces memory and improves cache use (sometimes it saves both).

## Techniques that save both

### `Span<T>` and `stackalloc`

```csharp
public static int SumCsv(ReadOnlySpan<char> line)
{
    int total = 0;
    foreach (Range range in line.Split(','))
    {
        total += int.Parse(line[range], CultureInfo.InvariantCulture);
    }

    // O(L) time, 0 heap allocations.
    return total;
}
```

`stackalloc` only for small, bounded sizes (rule of thumb: ≤ 1 KB); for variable
sizes, combine it with a pool:

```csharp
const int StackLimit = 256;
char[]? rented = null;
Span<char> buffer = length <= StackLimit
    ? stackalloc char[StackLimit]
    : (rented = ArrayPool<char>.Shared.Rent(length));
try
{
    // Use buffer[..length].
}
finally
{
    if (rented is not null)
    {
        ArrayPool<char>.Shared.Return(rented);
    }
}
```

### `ArrayPool<T>` and `ObjectPool<T>`

- `ArrayPool<T>.Shared.Rent(n)` can return an array **larger** than `n`: use only `[..n]`.
- Always return it in `finally`; never use the array after returning it.
- `ObjectPool<T>` (`Microsoft.Extensions.ObjectPool`) for objects that are expensive to build
  (large `StringBuilder` instances, parsers).

### Choose the right collection

`HashSet<int>` instead of `List<int>.Contains` saves CPU; `List<T>(capacity)` avoids
resizes and garbage; `SortedList` uses less RAM than `SortedDictionary` when there are few writes.

## Data layout and CPU cache

- Contiguous arrays of `struct` (structure of arrays or array of structures) have better
  locality than lists of objects scattered across the heap.
- Separating "hot" fields (read in the loop) from "cold" ones reduces the cache lines read.
- `readonly record struct` for small immutable values (about 16 bytes, the Framework Design Guidelines
  limit); above that,
  copying by value starts to cost more than the indirection of a class.

## GC configuration

Tune the GC **after** reducing allocations, and measure every change.

| Setting | MSBuild property / runtimeconfig | Effect |
|---|---|---|
| Server GC | `<ServerGarbageCollection>true</ServerGarbageCollection>` / `System.GC.Server` | One heap per core: more throughput, more RAM. ASP.NET Core enables it by default |
| DATAS | `<GarbageCollectionAdaptationMode>1</GarbageCollectionAdaptationMode>` / `System.GC.DynamicAdaptationMode` | Dynamically adjusts the number of Server GC heaps to the load; enabled by default since .NET 9 (with Server GC) |
| Concurrent GC | `<ConcurrentGarbageCollection>` / `System.GC.Concurrent` | Enabled by default; reduces gen2 pauses |
| Conserve memory | `System.GC.ConserveMemory` (0–9) | More compaction (more CPU) in exchange for less RAM; compacts the LOH if it is fragmented |
| Hard limit | `System.GC.HeapHardLimit` / `HeapHardLimitPercent` | Heap cap; in containers the default is 75% of the limit |
| LOH threshold | `System.GC.LOHThreshold` | 85,000 bytes by default; larger objects go to the Large Object Heap |

Workstation GC (the default in console apps) uses less memory; Server GC performs better with
many cores. In small containers, compare Server GC + DATAS against Workstation.

## Compilation and startup

| Option | Steady-state CPU | Startup | Size / RAM |
|---|---|---|---|
| JIT with Tiered PGO (default since .NET 8) | The best: optimizes with the real profile | Medium | Medium |
| ReadyToRun (`<PublishReadyToRun>true</PublishReadyToRun>`) | Similar after re-JIT of the hot methods | Faster | Larger binaries |
| Native AOT (`<PublishAot>true</PublishAot>`) | Good, without dynamic PGO | The fastest | Lower RAM and no JIT; reflection restrictions |

For long-running services, the JIT with dynamic PGO usually delivers the best throughput; for
serverless functions or CLIs, Native AOT offers the best startup and the smallest footprint.
