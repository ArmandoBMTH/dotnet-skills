# Worked examples (before → after)

Each case states time and space complexity and the CPU vs RAM balance. The code compiles on
`net10.0` / C# 14 with `ImplicitUsings` and `Nullable` enabled.

## Contents
- [1. Detecting duplicates](#1-detecting-duplicates)
- [2. Joining two collections](#2-joining-two-collections)
- [3. String building](#3-string-building)
- [4. Top-k elements](#4-top-k-elements)
- [5. Repeated subproblems (Fibonacci)](#5-repeated-subproblems-fibonacci)
- [6. Allocation-free parsing](#6-allocation-free-parsing)
- [7. Read-only lookup table](#7-read-only-lookup-table)

## 1. Detecting duplicates

Shows the classic trade-off: three correct solutions with different CPU and RAM costs.

```csharp
public static class DuplicateDetector
{
    // Time Θ(n²) worst case · Space O(1).
    public static bool HasDuplicateQuadratic(ReadOnlySpan<int> values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            for (int j = i + 1; j < values.Length; j++)
            {
                if (values[i] == values[j])
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Time O(n) average · Space O(n) (HashSet).
    public static bool HasDuplicateHashSet(ReadOnlySpan<int> values)
    {
        var seen = new HashSet<int>(values.Length);
        foreach (int value in values)
        {
            if (!seen.Add(value))
            {
                // Add returns false if it already existed: a single lookup.
                return true;
            }
        }

        return false;
    }

    // Time O(n log n) · Space O(log n) (introsort stack) · MODIFIES the input.
    public static bool HasDuplicateSortInPlace(Span<int> values)
    {
        values.Sort();
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] == values[i - 1])
            {
                return true;
            }
        }

        return false;
    }
}
```

| Variant | CPU | RAM | When |
|---|---|---|---|
| Quadratic | Θ(n²) | O(1) | Very small n (≲ 32) |
| `HashSet` | O(n) | O(n), ~tens of bytes per element | General case |
| Sort in place | O(n log n) | O(log n) | Very limited RAM and the input can be modified (or copied) |

## 2. Joining two collections

```csharp
public sealed record Order(int Id, int CustomerId, decimal Total);
public sealed record Customer(int Id, string Name);

public static class OrderReport
{
    // ❌ Θ(n · m): First scans customers for every order.
    public static List<(string Customer, decimal Total)> Slow(List<Order> orders, List<Customer> customers) =>
        orders.Select(o => (customers.First(c => c.Id == o.CustomerId).Name, o.Total)).ToList();

    // ✅ Θ(n + m) time · O(m) extra space.
    public static List<(string Customer, decimal Total)> Fast(List<Order> orders, List<Customer> customers)
    {
        Dictionary<int, Customer> byId = customers.ToDictionary(c => c.Id);
        var result = new List<(string, decimal)>(orders.Count);
        foreach (Order order in orders)
        {
            result.Add((byId[order.CustomerId].Name, order.Total));
        }

        return result;
    }

    // ✅ LINQ equivalent (.NET 10): Θ(n + m); includes orders without a customer.
    public static List<(string Customer, decimal Total)> WithLeftJoin(List<Order> orders, List<Customer> customers) =>
        orders.LeftJoin(customers, o => o.CustomerId, c => c.Id,
                          (o, c) => (c?.Name ?? "(no customer)", o.Total))
                .ToList();
}
```

With n = 50,000 orders and m = 10,000 customers: ~5·10⁸ comparisons versus ~6·10⁴ operations.

## 3. String building

```csharp
public static class CsvWriter
{
    // ❌ Θ(n² · L) in copies: each += copies everything accumulated so far.
    public static string JoinSlow(IReadOnlyList<string> fields)
    {
        string result = "";
        for (int i = 0; i < fields.Count; i++)
        {
            result += (i == 0 ? "" : ",") + fields[i];
        }

        return result;
    }

    // ✅ Θ(total characters), a single final allocation.
    public static string JoinFast(IEnumerable<string> fields) => string.Join(',', fields);

    // ✅ Incremental building with an estimated capacity (avoids resizes).
    public static string Build(IReadOnlyList<(string Key, int Value)> pairs)
    {
        var builder = new StringBuilder(capacity: pairs.Count * 16);
        foreach ((string key, int value) in pairs)
        {
            builder.Append(key).Append('=').Append(value).Append(';');
        }

        return builder.ToString();
    }
}
```

## 4. Top-k elements

```csharp
public static class TopK
{
    // O(n + k log k) average time (the runtime sorts only the first k with a partial quicksort),
    // O(n log n) worst case · Θ(n) space (OrderByDescending buffers the whole source).
    public static int[] WithLinq(IEnumerable<int> source, int k) =>
        source.OrderByDescending(x => x).Take(k).ToArray();

    // Θ(n log k) time · Θ(k) space: a min-heap of size k.
    public static int[] WithHeap(IEnumerable<int> source, int k)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        var heap = new PriorityQueue<int, int>(k);
        foreach (int value in source)
        {
            if (heap.Count < k)
            {
                heap.Enqueue(value, value);
            }
            else if (value > heap.Peek())
            {
                heap.DequeueEnqueue(value, value);
            }
        }

        var result = new int[heap.Count];
        for (int i = result.Length - 1; i >= 0; i--)
        {
            result[i] = heap.Dequeue();
        }

        // Descending order.
        return result;
    }
}
```

With n = 10⁶ and k = 10, both are close in time on average, but the heap keeps only k elements
instead of buffering a million and has no O(n log n) worst case. It also works in streaming mode
(an `IEnumerable` that does not fit in memory).

## 5. Repeated subproblems (Fibonacci)

```csharp
public static class Fibonacci
{
    // Θ(φⁿ) time · Θ(n) stack.
    public static long Naive(int n) => n < 2 ? n : Naive(n - 1) + Naive(n - 2);

    // Θ(n) time · Θ(n) RAM (memo) + Θ(n) stack: spends RAM to save CPU.
    public static long Memo(int n) => Memo(n, new long[n + 1]);

    private static long Memo(int n, long[] memo)
    {
        if (n < 2)
        {
            return n;
        }

        if (memo[n] != 0)
        {
            return memo[n];
        }

        return memo[n] = Memo(n - 1, memo) + Memo(n - 2, memo);
    }

    // Θ(n) time · Θ(1) RAM: tabulation with only the last two values.
    public static long Iterative(int n)
    {
        if (n < 2)
        {
            return n;
        }

        long previous = 0, current = 1;
        for (int i = 2; i <= n; i++)
        {
            (previous, current) = (current, previous + current);
        }

        return current;
    }
}
```

General pattern: memoization first (easy to derive), and if RAM matters, convert it to
tabulation that keeps only the necessary state. `long` overflows from n = 93 onward; use
`checked` or `BigInteger` if n can be larger.

## 6. Allocation-free parsing

```csharp
public static class LineParser
{
    // Θ(L) time, but it allocates: an array + one string per field.
    public static long SumAllocating(string line) =>
        line.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Sum(part => long.Parse(part, CultureInfo.InvariantCulture));

    // Θ(L) time · 0 heap allocations.
    public static long SumSpan(ReadOnlySpan<char> line)
    {
        long sum = 0;
        foreach (Range range in line.Split(','))
        {
            ReadOnlySpan<char> part = line[range];
            if (!part.IsEmpty)
            {
                sum += long.Parse(part, CultureInfo.InvariantCulture);
            }
        }

        return sum;
    }
}
```

Same asymptotic complexity; the difference is in GC pressure. In a process that parses
millions of lines, the span version eliminates gigabytes of garbage.

## 7. Read-only lookup table

```csharp
public static class CurrencyCatalog
{
    // Costlier to build than a Dictionary, faster reads: ideal for static data.
    private static readonly FrozenDictionary<string, int> s_decimalsByCode =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["EUR"] = 2, ["USD"] = 2, ["JPY"] = 0, ["KWD"] = 3,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly SearchValues<char> s_separators = SearchValues.Create(",;| ");

    public static int Decimals(string code) =>
        s_decimalsByCode.TryGetValue(code, out int decimals) ? decimals : 2;

    public static int FirstSeparator(ReadOnlySpan<char> text) => text.IndexOfAny(s_separators);
}
```

Usings required by the examples: `System.Buffers`, `System.Collections.Frozen`,
`System.Globalization`, `System.Text`.
