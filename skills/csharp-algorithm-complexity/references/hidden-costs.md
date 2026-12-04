# Hidden costs in C# / .NET

Code that looks O(n) or "free" but costs more in CPU or allocations.

## Contents
- [Hidden complexity](#hidden-complexity)
- [Hidden allocations](#hidden-allocations)
- [Runtime costs](#runtime-costs)
- [Async and concurrency](#async-and-concurrency)
- [Analyzers](#analyzers)

## Hidden complexity

### Linear search inside a loop → O(n·m)

```csharp
// ❌ O(n · m): List<T>.Contains scans the whole list on every iteration.
public static List<Order> Pending(List<Order> orders, List<int> blockedIds) =>
    orders.Where(o => !blockedIds.Contains(o.CustomerId)).ToList();

// ✅ O(n + m): building the HashSet costs O(m) once; each lookup is O(1).
public static List<Order> Pending(List<Order> orders, IEnumerable<int> blockedIds)
{
    HashSet<int> blocked = blockedIds.ToHashSet();
    return orders.Where(o => !blocked.Contains(o.CustomerId)).ToList();
}
```

### Multiple enumeration of `IEnumerable<T>` (CA1851)

```csharp
// ❌ Enumerates the sequence twice; if it is an EF query or an expensive yield, it runs twice.
public static double Average(IEnumerable<decimal> amounts) =>
    (double)(amounts.Sum() / amounts.Count());

// ✅ A single pass, O(n), without materializing.
public static double Average(IEnumerable<decimal> amounts)
{
    decimal sum = 0;
    long count = 0;
    foreach (decimal amount in amounts)
    {
        sum += amount;
        count++;
    }

    return count == 0 ? 0 : (double)(sum / count);
}
```

### String concatenation in a loop → O(n²)

Every `+=` copies the accumulated string. See the solved example in
[worked-examples.md](worked-examples.md#3-string-building).

### `Remove`/`Insert` at the start of a `List<T>` → O(n) per operation

Using `list.RemoveAt(0)` as a queue turns n operations into O(n²). Use `Queue<T>`.
To filter in place, `list.RemoveAll(pred)` is O(n) in total, versus O(n²) for calling `Remove` in a loop.

### `ElementAt(i)` / `Count()` on non-indexable sequences

In a `for (int i = 0; i < seq.Count(); i++) seq.ElementAt(i)` over a pure `IEnumerable<T>`,
each call iterates from the beginning → O(n²). Materialize once or use `foreach`.

### Sorting to get the minimum, maximum or top-k

`OrderBy(x => x).ToList()[0]` sorts everything: O(n log n). `Min()`/`MinBy()` are O(n).
For top-k use `PriorityQueue` → O(n log k).

### Expensive or poorly distributed hashing

- A `GetHashCode` that returns a constant turns `Dictionary` into O(n) per operation.
- Large `record`/`struct` keys: hashing and equality go through every field.
  Implement `IEquatable<T>` on structs used as keys (avoids boxing in `Equals(object)`).
- Use `HashCode.Combine(a, b, c)` to combine fields.

## Hidden allocations

| Pattern | Why it allocates | Alternative |
|---|---|---|
| Lambda that captures local variables | Creates a *closure* class + delegate | `static` lambda with state passed as an argument, or a plain loop |
| Boxing: struct passed as `object` or a non-generic interface | Copies the value to the heap | Generics with constraints (`where T : struct, IEquatable<T>`) |
| `foreach` over `IEnumerable<T>` (interface) | Enumerator on the heap if it is not devirtualized | Accept `List<T>`, `T[]` or `ReadOnlySpan<T>` in hot paths |
| `params T[]` | An array per call | `params ReadOnlySpan<T>` (C# 13+) |
| `ToList()`/`ToArray()` "just in case" | O(n) copy | Keep the query deferred or materialize only once |
| `string.Split`, `Substring`, `ToLower` | New strings | `ReadOnlySpan<char>`, `OrdinalIgnoreCase` comparisons |
| `new byte[size]` on every call | Garbage; if ≥ 85,000 bytes it goes to the LOH | `ArrayPool<byte>.Shared`, `stackalloc` if small |
| `Enum.ToString()`, `HasFlag` in older code | Reflection/boxing (improved in recent .NET versions) | Cache the names in a frozen dictionary if it is a hot path |
| `new JsonSerializerOptions()` per call (CA1869) | Rebuilds the metadata cache | A `static readonly` instance or a `JsonSerializerContext` (source generator) |
| `new Regex(...)` per call | Parses and compiles every time | `[GeneratedRegex]` (source generator) on a `partial` method |

## Runtime costs

- **Exceptions as control flow**: throwing and catching costs microseconds and captures the
  stack. Use `TryParse`, `TryGetValue`, `TryAdd`.
- **Double lookup** (CA1864, CA1868): `ContainsKey` + `Add`, `Contains` + `Add` on a `HashSet`.
  Use `TryAdd`, the `bool` returned by `HashSet.Add`, or
  `CollectionsMarshal.GetValueRefOrAddDefault` to update without a second lookup.
- **Copies of large structs**: passing structs larger than about 16 bytes (the Framework Design
  Guidelines limit) by value copies memory
  on every call; use `in` / `ref readonly` or make them `readonly struct`.
- **Virtual and interface calls** in tight loops: they prevent inlining. `sealed` classes
  and concrete types help JIT devirtualization (greatly improved in .NET 10).
- **Cache locality**: `LinkedList<T>`, trees and lists of objects scatter memory.
  A contiguous array of structs can beat a structure with a better Big-O for moderate n.
- **Reflection** (`GetProperty`, `Activator.CreateInstance`) in hot paths: cache delegates
  or use source generators.

## Async and concurrency

- `async` allocates a state machine if the operation does not complete synchronously. For
  methods that almost always complete synchronously and are called a huge number of times, consider `ValueTask`
  (consumed only once).
- Do not block with `.Result` / `.Wait()`: it causes *thread-pool starvation* (latency, not Big-O).
- `Parallel.For` / PLINQ reduce wall-clock time, **not** total work: O(n) is still
  O(n) in total CPU, plus the coordination cost. Useful only if there are free cores and enough work per
  element.
- Use `System.Threading.Lock` (.NET 9+) instead of `lock(object)` for new critical sections.

## Analyzers

Enable in the `.csproj`:

```xml
<PropertyGroup>
  <AnalysisLevel>latest-recommended</AnalysisLevel>
</PropertyGroup>
```

To see all the performance rules, use `<AnalysisMode>All</AnalysisMode>` on a review
branch. Rules verified by building with the .NET 10 SDK:

| Rule | Detects |
|---|---|
| CA1829 | `Enumerable.Count()` when the `Count`/`Length` property exists |
| CA1851 | Possible multiple enumeration of `IEnumerable<T>` |
| CA1860 | `Any()` instead of comparing `Length`/`Count` with 0 |
| CA1861 | Constant arrays created on every call (use `static readonly`) |
| CA1862 | Case-insensitive comparison using `ToLower`/`ToUpper` |
| CA1864 | `ContainsKey` + `Add` instead of `TryAdd` |
| CA1866 | `StartsWith(string)` with a single character instead of `StartsWith(char)` |
| CA1868 | `Contains` before `Add`/`Remove` on an `ISet<T>` |
| CA1869 | A new `JsonSerializerOptions` on every operation |
| CA1870 | `IndexOfAny` with a literal array instead of a cached `SearchValues` |
