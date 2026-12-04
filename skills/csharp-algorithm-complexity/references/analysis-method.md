# Method for deriving complexity in C#

## Contents
- [Notation](#notation)
- [Which case to analyze](#which-case-to-analyze)
- [Composition rules](#composition-rules)
- [Loops](#loops)
- [Recursion](#recursion)
- [Amortized analysis](#amortized-analysis)
- [Space complexity](#space-complexity)
- [Multiple input variables](#multiple-input-variables)
- [Reference complexity classes](#reference-complexity-classes)

## Notation

| Notation | Meaning | Use in the report |
|---|---|---|
| O(f(n)) | Upper bound | "Never worse than…" (the most common) |
| Ω(f(n)) | Lower bound | "At least…" (e.g. comparison sorting is Ω(n log n)) |
| Θ(f(n)) | Tight bound (upper and lower) | When the cost is exactly of that order |

Report Θ when the bound is tight; O when you only know the upper limit.
Constants and lower-order terms are dropped: 3n² + 10n + 5 → Θ(n²).

## Which case to analyze

- **Worst case**: mandatory. It is the one that protects against adversarial inputs (e.g. hash collisions).
- **Average / expected case**: the relevant one for hashing (`Dictionary`, `HashSet`) and Quicksort.
- **Amortized**: for structures that grow (`List<T>.Add`, `StringBuilder.Append`, `Dictionary.Add`).

Always state which one you report: "O(1) amortized, O(n) worst case when resizing".

## Composition rules

```csharp
// Sequence → they add up: O(n) + O(m) = O(n + m).
foreach (Item firstItem in first)
{
    // O(1).
    Process(firstItem);
}

foreach (Item secondItem in second)
{
    // O(1).
    Process(secondItem);
}

// Nesting → they multiply: O(n · m).
foreach (Item firstItem in first)
{
    foreach (Item secondItem in second)
    {
        // O(1).
        Process(firstItem, secondItem);
    }
}

// A call inside a loop → multiplies by the cost of the call.
foreach (Item firstItem in first)
{
    // List<T>.Contains is O(m) → total O(n · m).
    if (list.Contains(firstItem))
    {
        Process(firstItem);
    }
}

// Conditional → take the most expensive branch in the worst case.
if (flag)
{
    // O(n log n).
    SortItems(items);
}
else
{
    // O(n) → worst case O(n log n).
    SumItems(items);
}
```

## Loops

| Pattern | Iterations | Complexity |
|---|---|---|
| `for (int i = 0; i < n; i++)` | n | Θ(n) |
| `for (int i = 0; i < n; i += 2)` | n/2 | Θ(n) |
| `for (int i = 1; i < n; i *= 2)` | log₂ n | Θ(log n) |
| `for (i…n) for (j…n)` | n² | Θ(n²) |
| `for (i = 0; i < n; i++) for (j = i + 1; j < n; j++)` | n(n−1)/2 | Θ(n²) |
| `for (i…n) for (j = 1; j < n; j *= 2)` | n log n | Θ(n log n) |
| Two pointers that only move forward (`left++`/`right--`) | ≤ n | Θ(n) |
| Sliding window: each element enters and leaves once | ≤ 2n | Θ(n) |

Watch out for **dependent** loops: an inner `while` that advances a global pointer
(two pointers, sliding window) does not multiply; analyze it by the total number of moves.

## Recursion

1. Write the recurrence: `T(n) = a·T(n/b) + f(n)`.
2. Solve it with the **master theorem** when it applies (with `c = log_b a`):

| Case | Condition | Result | Example |
|---|---|---|---|
| 1 | f(n) = O(n^(c−ε)) | Θ(n^c) | Traversing a complete binary tree: T(n) = 2T(n/2) + O(1) → Θ(n) |
| 2 | f(n) = Θ(n^c · logᵏ n) | Θ(n^c · logᵏ⁺¹ n) | Merge sort: T(n) = 2T(n/2) + Θ(n) → Θ(n log n) |
| 3 | f(n) = Ω(n^(c+ε)) and the regularity condition | Θ(f(n)) | T(n) = 2T(n/2) + Θ(n²) → Θ(n²) |

Binary search: T(n) = T(n/2) + O(1) → case 2 with c = 0 → Θ(log n).

3. If the recursion **does not divide** the problem (`T(n) = T(n−1) + T(n−2)`), use the
   recursion tree: naive Fibonacci is Θ(φⁿ) ≈ O(1.618ⁿ). Memoization reduces it to Θ(n).

```csharp
// Θ(φⁿ) time, Θ(n) stack space.
static long FibNaive(int n) => n < 2 ? n : FibNaive(n - 1) + FibNaive(n - 2);
```

**Stack depth**: each level of recursion takes up a frame on the stack (1 MB per thread by
default on Windows; on Linux/macOS it depends on the system). A recursion of depth Θ(n) with
n ≈ 10⁵ can throw `StackOverflowException`, which **cannot be caught**. Prefer iterative
versions or ones with an explicit `Stack<T>` for unbounded depths.

## Amortized analysis

`List<T>` doubles its capacity when it fills up. A particular insertion can cost O(n) (copy),
but n insertions cost O(n) in total → **O(1) amortized** per `Add`.

```csharp
// Capacity grows 4, 8, 16, … → ~log₂ n copies.
var list = new List<int>();

// No resizes: same Big-O, less CPU and garbage.
var sized = new List<int>(capacity: n);
```

The same applies to `Dictionary`, `HashSet`, `StringBuilder`, `Queue<T>`, `Stack<T>`. Providing the
initial capacity does not change the Big-O, but it eliminates copies and wasted memory.

## Space complexity

Report separately:

| Concept | What it includes | Example |
|---|---|---|
| Auxiliary space | Extra memory beyond the input | `HashSet` of seen items → Θ(n) |
| Recursion stack | Depth × frame size | Recursive DFS → Θ(depth) |
| Heap allocations | Bytes allocated per operation (GC pressure) | `Split` → n new strings |
| Retained memory | What survives after the call (caches, memos) | Memoization dictionary |

An algorithm can be Θ(1) in auxiliary space and still allocate a lot (e.g. LINQ with
closures in a loop). BenchmarkDotNet measures the `Allocated` column for this purpose.

## Multiple input variables

Do not collapse everything into `n`. If a method receives `orders` (n) and `products` (m), the
correct complexity may be O(n + m) or O(n · m), and the difference matters. Define each variable in the report:

> n = number of orders, m = number of products in the catalog, k = requested results.

For strings, use the length (`L`) in addition to the number of elements: comparing two strings is
O(L), so sorting n strings is O(n log n · L).

## Reference complexity classes

Approximate number of operations that 1 second of CPU can handle (a rough guide; it depends on the
cost per operation):

| Complexity | Manageable n | Example in .NET |
|---|---|---|
| O(1) | any | `Dictionary` lookup, `array[i]` access |
| O(log n) | any | `Array.BinarySearch`, `SortedSet<T>.Contains` |
| O(n) | ~10⁸ | Iterating an array, `Span<T>.IndexOf` (vectorized) |
| O(n log n) | ~10⁷ | `Array.Sort`, `List<T>.Sort`, `OrderBy` |
| O(n²) | ~10⁴ | Nested loops over the same collection |
| O(2ⁿ), O(n!) | ~25, ~11 | Brute-force subsets, permutations |
