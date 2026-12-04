# Cost of BCL collections and APIs (.NET 10)

The complexities come from the official documentation (the "Collections and data
structures" page and the *Remarks* sections of each API). n = elements in the collection.

## Contents
- [Official mutable vs immutable table](#official-mutable-vs-immutable-table)
- [Mutable collections](#mutable-collections)
- [Frozen and immutable collections](#frozen-and-immutable-collections)
- [Concurrent collections](#concurrent-collections)
- [Strings](#strings)
- [Arrays and Span](#arrays-and-span)
- [LINQ](#linq)
- [How to choose](#how-to-choose)

## Official mutable vs immutable table

Reproduced from Microsoft Learn, *Collections and data structures → Algorithmic complexity of collections*:

| Mutable | Amortized | Worst case | Immutable | Complexity |
|---|---|---|---|---|
| `Stack<T>.Push` | O(1) | O(n) | `ImmutableStack<T>.Push` | O(1) |
| `Queue<T>.Enqueue` | O(1) | O(n) | `ImmutableQueue<T>.Enqueue` | O(1) |
| `List<T>.Add` | O(1) | O(n) | `ImmutableList<T>.Add` | O(log n) |
| `List<T>.Item[Int32]` | O(1) | O(1) | `ImmutableList<T>.Item[Int32]` | O(log n) |
| `List<T>.Enumerator` | O(n) | O(n) | `ImmutableList<T>.Enumerator` | O(n) |
| `HashSet<T>.Add`, lookup | O(1) | O(n) | `ImmutableHashSet<T>.Add` | O(log n) |
| `SortedSet<T>.Add` | O(log n) | O(n) | `ImmutableSortedSet<T>.Add` | O(log n) |
| `Dictionary<T>.Add` | O(1) | O(n) | `ImmutableDictionary<T>.Add` | O(log n) |
| `Dictionary<T>` lookup | O(1) | O(1), or strictly O(n) | `ImmutableDictionary<T>` lookup | O(log n) |
| `SortedDictionary<T>.Add` | O(log n) | O(n log n) | `ImmutableSortedDictionary<T>.Add` | O(log n) |

The O(n) worst cases of the mutable structures correspond to resizes or to
degenerate hash collisions.

## Mutable collections

| Type | Access / lookup | Insert | Remove | Notes |
|---|---|---|---|---|
| `T[]` | index O(1); search O(n); `Array.BinarySearch` O(log n) if sorted | — | — | Contiguous, the most cache-friendly |
| `List<T>` | index O(1); `Contains`/`IndexOf` O(n) | `Add` O(1) amort.; `Insert(i)` O(n) | `RemoveAt(last)` O(1); `Remove`/`RemoveAt(i)` O(n) | `Sort` O(n log n) introsort, not stable |
| `Dictionary<TKey,TValue>` | O(1) average | O(1) amort. | O(1) | No guaranteed order |
| `HashSet<T>` | `Contains` O(1) average | O(1) amort. | O(1) | Set operations O(n) |
| `OrderedDictionary<TKey,TValue>` (.NET 9+) | by key O(1); by index O(1) | `Add` O(1) amort.; `Insert(i)` O(n) | O(n) (shifts the array) | Preserves insertion order |
| `SortedDictionary<TKey,TValue>` | O(log n) | O(log n) | O(log n) | Red-black tree, one node per element |
| `SortedList<TKey,TValue>` | O(log n) binary search; index O(1) | O(n) (O(log n) if appended at the end in order) | O(n) | Parallel arrays: less memory than `SortedDictionary` |
| `SortedSet<T>` | O(log n) | O(log n) | O(log n) | `GetViewBetween` for ranges |
| `LinkedList<T>` | `Find` O(n) | `AddFirst`/`AddLast`/`AddAfter(node)` O(1) | `Remove(node)` O(1) | One object per node: poor cache locality |
| `Queue<T>` / `Stack<T>` | `Peek` O(1) | O(1) amort. | O(1) | Circular buffer / array |
| `PriorityQueue<TElement,TPriority>` | `Peek` O(1) | `Enqueue` O(log n) | `Dequeue` O(log n) | Quaternary (4-ary) heap, not stable |
| `BitArray` | O(1) | — | — | 1 bit per element; ideal for dense flags |

## Frozen and immutable collections

| Type | Creation | Read | When to use |
|---|---|---|---|
| `FrozenDictionary<TKey,TValue>` / `FrozenSet<T>` (.NET 8+) | More expensive than `Dictionary` (analyzes the keys to choose the best strategy) | O(1), faster than `Dictionary` | Data created once and read many times (configuration, catalogs) |
| `ImmutableArray<T>` | O(n) | index O(1) | Immutable snapshot with the cost of an array |
| `ImmutableList<T>` | O(n log n) | index O(log n) | Many versions that share structure |
| `ImmutableDictionary<TKey,TValue>` | — | O(log n) | Concurrent snapshots; use `Builder` for bulk loads |

`ImmutableList<T>` in an indexed `for` loop is O(n log n); with `foreach` it is O(n).

## Concurrent collections

| Type | Operation | Cost |
|---|---|---|
| `ConcurrentDictionary<TKey,TValue>` | Lock-free `TryGetValue`, `TryAdd`/`AddOrUpdate` with per-segment locking | O(1) average |
| `ConcurrentDictionary.Count` / `IsEmpty` | Takes all the locks | O(segments), avoid it in hot paths |
| `ConcurrentQueue<T>` / `ConcurrentStack<T>` | Enqueue / Dequeue | O(1), lock-free |
| `Channel<T>` (`System.Threading.Channels`) | Asynchronous producer/consumer | O(1) per operation; prefer it over `BlockingCollection<T>` in async code |

## Strings

`string` is immutable: every "modification" creates a new string of length L.

| Operation | Cost | Alternative |
|---|---|---|
| `a + b` | O(La + Lb) and one allocation | — |
| `s += x` in a loop of n iterations | O(n²) in total copies | `StringBuilder` O(n) amort., `string.Join`, `string.Concat` |
| `Substring` | O(L) and an allocation | `AsSpan(start, length)` O(1) with no allocation |
| `Split` | O(L) + one string per part + array | `ReadOnlySpan<char>.Split(...)` with no allocations |
| `IndexOf(char)` / `Contains` | O(L), vectorized | `SearchValues<char>` for several characters |
| `Equals` / `CompareTo` | O(L) | `StringComparison.Ordinal` is the cheapest |
| `GetHashCode` | O(L) | Cache it if the key is looked up many times |
| Interpolation `$"..."` | Uses `DefaultInterpolatedStringHandler` (no boxing of values) | `string.Create` for high-volume fixed formats |

## Arrays and Span

| Operation | Cost |
|---|---|
| `Array.Sort` / `MemoryExtensions.Sort(Span<T>)` | O(n log n) introsort, in place |
| `Array.BinarySearch` / `MemoryExtensions.BinarySearch` | O(log n) |
| `Span<T>.IndexOf`, `SequenceEqual`, `Fill`, `CopyTo`, `Reverse` | O(n), vectorized (SIMD) when the type allows it |
| `AsSpan()`, `Slice()` | O(1), no copy and no allocation |
| `ToArray()` | O(n) and an allocation |

## LINQ

| Operator | Time | Extra memory |
|---|---|---|
| `Where`, `Select`, `Skip`, `Take` | O(n) deferred | O(1) + iterator (allocation) |
| `Count()` | O(1) if the source is `ICollection<T>`; otherwise O(n), iterating everything | — |
| `Any()`, `First()` (no predicate) | O(1): it only requests the first element | — |
| `Any(pred)`, `First(pred)`, `Count(pred)` | O(n) worst case | — |
| `Contains` | O(1) on `HashSet<T>`/`ISet<T>`; O(n) otherwise | — |
| `Distinct`, `ToHashSet`, `GroupBy`, `ToDictionary`, `CountBy`, `AggregateBy` | O(n) average | O(n) |
| `OrderBy` + full enumeration | O(n log n) | O(n) (copy) |
| `OrderBy(...).First()` | O(n): LINQ resolves it in a single pass, without sorting | O(1) |
| `Join`, `GroupJoin`, `LeftJoin`/`RightJoin` (.NET 10) | O(n + m) | O(m) hash table of the inner side |
| `SelectMany` | O(total elements) | iterators |
| `ToList`, `ToArray` | O(n) | O(n) |
| `Reverse`, `Last()` on a non-indexable sequence | O(n) | O(n) for `Reverse` |

LINQ is correct and readable; in measured hot paths, a `foreach` loop over a `Span<T>`/array
avoids iterators, delegates and closures.

## How to choose

| Need | Collection |
|---|---|
| Lookup by key, changing data | `Dictionary<TKey,TValue>` |
| Lookup by key, data fixed after startup | `FrozenDictionary<TKey,TValue>` |
| Does the element exist? | `HashSet<T>` / `FrozenSet<T>` |
| Ordering by key + ranges | `SortedDictionary` (many writes) / `SortedList` (few writes, less RAM) |
| Top-k, Dijkstra, scheduling | `PriorityQueue<TElement,TPriority>` |
| FIFO / LIFO | `Queue<T>` / `Stack<T>` |
| Insertion order + lookup by key | `OrderedDictionary<TKey,TValue>` |
| Async producer/consumer | `Channel<T>` |
| Many concurrent reads, few writes | `FrozenDictionary` replaced atomically, or `ConcurrentDictionary` |
