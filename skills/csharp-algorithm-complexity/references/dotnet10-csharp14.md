# .NET 10 and C# 14: what affects performance

.NET 10 (November 2025) is an **LTS** release (3 years of support). C# 14 is the default
language version when targeting `net10.0`. Every API on this page was verified by compiling with the
10.0.404 SDK.

## Contents
- [Automatic JIT improvements](#automatic-jit-improvements)
- [C# 14](#c-14)
- [Library APIs useful for algorithms](#library-apis-useful-for-algorithms)
- [Inherited from .NET 8 and 9 and still recommended](#inherited-from-net-8-and-9-and-still-recommended)
- [Implications for the analysis](#implications-for-the-analysis)

## Automatic JIT improvements

They require no code changes, but they change which patterns are expensive:

| Improvement | Practical effect |
|---|---|
| Devirtualization of interface methods on arrays | `foreach` over a `T[]` seen as `IEnumerable<T>`/`IList<T>` can be inlined; less abstraction penalty |
| Stack allocation of small fixed-size arrays (value and reference types) | Local arrays that do not escape the method no longer allocate on the heap |
| Escape analysis for delegates | A delegate object that does not escape can live on the stack (the *closure* still goes to the heap) |
| Escape analysis of local struct fields | Objects referenced only by non-escaping local structs are no longer considered "escaped" |
| Physical promotion of struct arguments | Members of small structs are passed directly in registers |
| Graph-based loop recognition, loop inversion | More loops get optimized (cloning, bounds-check elimination) |
| Inlining of methods with `try/finally` and a larger inlining budget | Less overhead for small methods with `using`/`lock` |
| Bounds-check elimination on `static readonly` arrays | Faster static lookup tables |
| Code block layout (3-opt) | Better use of the instruction cache |

Consequence: the constant cost of abstractions (interfaces over arrays, local
delegates) is lower than in .NET 8/9. **Measure again** before rewriting abstract code
"for performance" based on older articles.

## C# 14

| Feature | Use in efficient code |
|---|---|
| First-class implicit span conversions | Arrays and `Span<T>` convert implicitly to `ReadOnlySpan<T>`, also as receivers of extension methods: a single API based on `ReadOnlySpan<T>` serves all of them |
| Extension members (`extension(...) { }`) | Extension properties and operators; useful for high-performance APIs over spans without wrapping types |
| `field` keyword | Properties with logic (validation, lazy initialization) without declaring the backing field |
| Null-conditional assignment (`a?.B = x`) | Fewer explicit branches; no performance impact |
| User-defined compound assignment operators (`+=`) | Large types (vectors, accumulators) can mutate in place instead of creating a new instance |
| Modifiers on simple lambda parameters (`(ref x) => ...`) | Lambdas with `ref`/`in`/`out` without writing the types |

Verified example (does not compile with `LangVersion` 13):

```csharp
public static class SpanMath
{
    extension<T>(ReadOnlySpan<T> span) where T : INumber<T>
    {
        public T Sum()
        {
            T total = T.Zero;
            foreach (T value in span)
            {
                total += value;
            }

            return total;
        }
    }
}

int[] values = [5, 3, 8, 1];

// C# 14: the array converts to ReadOnlySpan<int> as the receiver.
int total = values.Sum();
```

> Note: span conversions can change which overload is chosen in existing code
> (see the .NET 10 *C# compiler breaking changes*). If a project migrates to C# 14 and the
> behavior of `Contains`/`Reverse` on arrays changes, review that page.

## Library APIs useful for algorithms

| API | Version | Use |
|---|---|---|
| `Enumerable.LeftJoin` / `RightJoin` | .NET 10 | O(n + m) outer joins without the `GroupJoin` + `SelectMany` + `DefaultIfEmpty` pattern |
| `OrderedDictionary<TKey,TValue>.TryAdd(key, value, out int index)` and `TryGetValue(key, out value, out int index)` | .NET 10 | Get the index without a second lookup |
| `ZipArchive` in Update mode | .NET 10 | No longer loads all entries into memory |
| `System.Numerics.Tensors` | .NET 10 (stable, NuGet package) | Vectorized numeric operations over spans |
| `JsonSerializer` with `PipeReader` | .NET 10 | Streaming deserialization without an intermediate buffer |

## Inherited from .NET 8 and 9 and still recommended

| API | Since | Purpose |
|---|---|---|
| `FrozenDictionary` / `FrozenSet` | .NET 8 | Fast reads of immutable data |
| `SearchValues<T>` | .NET 8 | Search for any of a set of values (vectorized) |
| `CollectionsMarshal.AsSpan(list)` | .NET 5 | Iterate a `List<T>` as a span (do not modify the list meanwhile) |
| `CollectionsMarshal.GetValueRefOrAddDefault` | .NET 6 | Update a `Dictionary` with a single lookup |
| `CountBy`, `AggregateBy`, `Index` (LINQ) | .NET 9 | Group and count in O(n) without an intermediate `GroupBy` |
| `Dictionary.GetAlternateLookup<ReadOnlySpan<char>>()` | .NET 9 | Look up `string` keys with a span, without allocating the string |
| Generic `OrderedDictionary<TKey,TValue>` | .NET 9 | Insertion order + lookup by key |
| `System.Threading.Lock` | .NET 9 | More efficient locking than `lock(object)` |
| `params ReadOnlySpan<T>` | C# 13 | Variadic methods without allocating arrays |
| `MemoryExtensions.Split(ReadOnlySpan<char>, char)` | .NET 9 | Split without allocating (returns ranges) |

## Implications for the analysis

1. Asymptotic complexity does **not** change with the JIT improvements; the constants and
   the allocations do. Report both separately.
2. Measurements taken on .NET 6/8 may be outdated: rerun the benchmarks on `net10.0`.
3. To compare implementations, mark the current one with `[Benchmark(Baseline = true)]` and read the
   `Ratio` column (see [benchmarking.md](benchmarking.md)).
4. This skill targets only .NET 10 LTS / C# 14: do not propose APIs or features marked
   "Added in .NET 11" / "C# 15" even if they appear in the documentation. If the project uses another
   version, state it in the report.
