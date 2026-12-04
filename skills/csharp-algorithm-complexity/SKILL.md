---
name: csharp-algorithm-complexity
description: Analyzes the time and space complexity (Big-O, worst/average/amortized) and the real-world efficiency of C# 14 / .NET 10 code, finds hidden costs (LINQ, allocations, boxing, wrong collections, GC pressure), proposes optimized alternatives that balance CPU against RAM, and validates them with BenchmarkDotNet. Use when writing, reviewing or optimizing C# algorithms, data-structure choices or hot paths, or when asked about complexity, performance, memory usage, allocations or throughput in .NET.
when_to_use: Trigger on "algorithmic complexity", "Big-O", "efficiency", "optimize this method", "it's slow", "uses too much memory", "CPU usage", "allocations", "benchmark", or any review of .cs code where performance matters.
argument-hint: "[file.cs | Class.Method | benchmark <project-path>]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# Algorithmic complexity and efficiency in C# 14 / .NET 10

Goal: give a **justified** diagnosis of how much an algorithm costs in CPU and RAM,
and propose the alternative with the best balance for the real context, measured rather than assumed.

Arguments received: $ARGUMENTS

## Principles

1. **Complexity class first, constants second.** Going from O(n²) to O(n) gains more
   than any micro-optimization. Only once the complexity is right do you go after
   allocations, copies and virtual calls.
2. **The real size of `n` decides.** With a small n, a linear O(n) over a contiguous array can
   beat an O(1) with hashing. Ask about or estimate the range of `n` before concluding.
3. **Time and memory are traded against each other.** Every proposal states what it gains and what it pays
   (CPU, RAM, heap allocations, code complexity).
4. **Measure before and after.** No performance claim is accepted without
   BenchmarkDotNet with `[MemoryDiagnoser]` and at least two input sizes.
5. **Readability by default.** Only measured *hot paths* justify more complex code
   (`Span<T>`, pooling, `stackalloc`). Never `unsafe` without a measurement that demands it.

## Workflow

Copy this list and check it off as you go:

```
- [ ] 1. Context: size of n, execution frequency, RAM/CPU/latency limits
- [ ] 2. Input variables defined (n, m, k…) and what they represent
- [ ] 3. Time complexity: worst case, average case and amortized
- [ ] 4. Space complexity: auxiliary memory + heap allocations (GC pressure)
- [ ] 5. Hidden .NET costs reviewed (LINQ, boxing, closures, collections)
- [ ] 6. Alternative(s) with their CPU vs RAM balance
- [ ] 7. Before/after benchmark with several N
- [ ] 8. Final report using the template
```

### 1. Context
Identify: the expected range of `n` (100, 10⁵, 10⁸), whether it is a *hot path* (per request, per row,
per event), whether it runs in a container with a memory limit, and whether the priority is throughput,
latency (p99) or memory. If a piece of data that changes the recommendation is missing, ask for it.

### 2–4. Derive the complexity
Follow the method in [references/analysis-method.md](references/analysis-method.md): sum and
product rules, dependent nested loops, recursion (recursion tree, master theorem),
amortized analysis and auxiliary vs total space (including the recursion stack).
For the cost of each BCL operation use [references/bcl-collections.md](references/bcl-collections.md).

### 5. Hidden costs
Go through the list in [references/hidden-costs.md](references/hidden-costs.md): multiple
enumeration of `IEnumerable<T>`, `Contains` on `List<T>` inside loops, string
concatenation, boxing, closures, unnecessary `ToList()` calls, exceptions as control flow, etc.

### 6. Propose the alternative
Use the decision matrix in [references/memory-vs-cpu.md](references/memory-vs-cpu.md) to
choose between precomputing, caching, *pooling*, `Span<T>`, frozen structures or recomputing.
Take advantage of the .NET 10 / C# 14 improvements in [references/dotnet10-csharp14.md](references/dotnet10-csharp14.md).
There are end-to-end solved cases in [references/worked-examples.md](references/worked-examples.md).

### 7. Measure
Create a benchmark project from the template:

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/new-benchmark.sh <destination-directory> <ProjectName>
dotnet run -c Release --project <destination-directory> -- --filter '*'
```

Methodology, diagnosers and profiling tools (`dotnet-counters`, `dotnet-trace`)
in [references/benchmarking.md](references/benchmarking.md). If you cannot run the benchmark,
say so explicitly and mark the conclusion as **estimated**.

### 8. Report
Deliver the result using [assets/report-template.md](assets/report-template.md).

## Quick decision rules

| Symptom in the code | Typical complexity | Preferred action |
|---|---|---|
| `list.Contains(x)` / `IndexOf` inside a loop | O(n·m) | `HashSet<T>` or `Dictionary<TKey,TValue>` → O(n+m) |
| Nested loops comparing everything against everything | O(n²) | Hashing, sort + two pointers, or sliding window |
| `s += …` in a loop | O(n²) in copies | `StringBuilder`, `string.Join`, `string.Create` |
| `OrderBy(...).Take(k)` with k ≪ n | O(n + k log k) average (partial quicksort), O(n log n) worst case; materializes the whole source | `PriorityQueue<TElement,TPriority>` → O(n log k) time, O(k) memory, streams the source |
| Recursion that recomputes subproblems | Exponential | Memoization (more RAM) or iterative tabulation (less RAM) |
| Lookup table that does not change after startup | O(1) with a high constant | `FrozenDictionary` / `FrozenSet` |
| Search for several characters or values | O(n·k) | `SearchValues<T>` cached in a `static readonly` field |
| `Split` / `Substring` in bulk parsing | O(n) allocations | `ReadOnlySpan<char>` + `Split` on the span, zero allocations |
| Large temporary buffer on every call | GC/LOH pressure | `ArrayPool<T>.Shared` with `try/finally` |
| `IEnumerable<T>` iterated several times | k·O(n) + side effects | Materialize once or redesign into a single pass |

## Standards for the code you propose

- `net10.0`, C# 14 (the default version of the .NET 10 SDK), `<Nullable>enable</Nullable>`,
  `<ImplicitUsings>enable</ImplicitUsings>`. No .NET 11 / C# 15 and no `Microsoft.*` 11.x packages.
- File-scoped namespaces, collection expressions (`[1, 2, 3]`), `sealed` classes when
  they are not designed for inheritance, `static` for stateless methods, `readonly struct` for small
  immutable values.
- .NET naming conventions (PascalCase for types and public members, camelCase for
  locals/parameters, `_camelCase` for private instance fields, `s_camelCase` for private static
  fields); the full rules, English comments and XML docs are in the `csharp-coding-standards` skill.
- Explicit string comparisons (`StringComparison.Ordinal` / `OrdinalIgnoreCase`).
- Logging and telemetry in hot paths: `[LoggerMessage]` (no cost when the level is disabled), levels and sampling; the
  measured costs are in the `dotnet-opentelemetry` skill.
- Resilience pipelines on hot paths: build them once and reuse them (state overloads avoid closures); retries
  multiply the cost of every failing call (`dotnet-resilience` skill).
- Enable the performance analyzers: `<AnalysisLevel>latest-recommended</AnalysisLevel>`.
  Verified key rules: CA1829, CA1851, CA1860, CA1861, CA1862, CA1864, CA1866, CA1868,
  CA1869, CA1870 (details in [references/hidden-costs.md](references/hidden-costs.md#analyzers)).

## Dependency licenses (mandatory rule)

Optimizations are done with the BCL and `Microsoft.Extensions.*`. If a proposal requires
a NuGet package, only **free, royalty-free, permissively licensed** libraries are allowed
(MIT, Apache-2.0, BSD or another license in the permissive allow-list of the `csharp-design-patterns` skill); never paid, commercial or copyleft ones. BenchmarkDotNet
(MIT) and all of its dependencies comply. The full policy, the banned libraries and the
license checker are in the **csharp-design-patterns** skill
([licensing.md](../csharp-design-patterns/references/licensing.md)):

```bash
bash ${CLAUDE_SKILL_DIR}/../csharp-design-patterns/scripts/check-licenses.sh <project.csproj>
```

## What NOT to do

- Conclude "it's faster" with `Stopwatch` and a single run: tiered JIT, dynamic
  PGO and the GC skew the result. Use BenchmarkDotNet in `Release`.
- Call `GC.Collect()` to "free memory" in production code.
- Rewrite with `unsafe`, pointers or hardware intrinsics without a benchmark that justifies it.
- Confuse heap allocations with space complexity: an algorithm that is O(1) in space can
  allocate millions of temporary objects, and an O(n) one may allocate nothing (`stackalloc`, pool).
- Optimize code that is not on the *hot path* at the expense of readability.

## Related skills

- `csharp-coding-standards`: naming and documentation of the code this skill proposes.
- `csharp-design-patterns`: license policy (`check-licenses.sh`) for benchmark and collection packages.
- `entity-framework-core`: query cost, projections and bulk operations on the database.
- `dotnet-opentelemetry`: measured cost of logging and telemetry in hot paths.
- `dotnet-resilience`: retries multiply the cost of every failing call; pipelines built once.
- `dotnet-testing`: performance assertions belong in benchmarks, not in unit tests.

## References

- [references/analysis-method.md](references/analysis-method.md) — how to derive Big-O in C# (time and space).
- [references/bcl-collections.md](references/bcl-collections.md) — cost of collection, string and LINQ operations.
- [references/hidden-costs.md](references/hidden-costs.md) — hidden costs and CA analyzers.
- [references/memory-vs-cpu.md](references/memory-vs-cpu.md) — RAM vs CPU balance and GC configuration.
- [references/dotnet10-csharp14.md](references/dotnet10-csharp14.md) — .NET 10 / C# 14 features that affect performance.
- [references/benchmarking.md](references/benchmarking.md) — BenchmarkDotNet and diagnostics.
- [references/worked-examples.md](references/worked-examples.md) — before/after cases.
- [references/sources.md](references/sources.md) — official documentation and community sources.
- [assets/report-template.md](assets/report-template.md) — report format.
- [assets/benchmark-template/](assets/benchmark-template/) — BenchmarkDotNet project ready to copy.
