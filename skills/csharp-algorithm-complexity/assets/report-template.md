# Complexity analysis: `<Class.Method>`

## Context
- **Variables**: n = <what it is>, m = <what it is>, k = <what it is>
- **Expected size**: n ≈ <range>
- **Frequency**: <per request | per batch | startup>
- **Constraints**: <container RAM limit, target latency, throughput>
- **Runtime**: .NET 10 (`net10.0`), C# 14

## Current diagnosis

| Metric | Value | Justification |
|---|---|---|
| Time (worst case) | O(…) | <line/pattern that determines it> |
| Time (average / amortized) | O(…) | |
| Auxiliary space | O(…) | |
| Heap allocations | <per operation> | <which objects are created> |

**Hidden costs found**
1. <pattern> in `<file>:<line>` → <impact>

## Proposal

```csharp
// Proposed code.
```

| Metric | Before | After |
|---|---|---|
| Time | O(…) | O(…) |
| Space | O(…) | O(…) |
| Allocations | … | … |

**CPU vs RAM balance**: <what is gained, what is paid and why it pays off in this context>

## Measurement

Environment: <CPU, OS, SDK>, BenchmarkDotNet <version>, `Release` configuration.

| Method | N | Mean | Ratio | Allocated |
|---|---|---|---|---|
| Current (baseline) | | | 1.00 | |
| Proposed | | | | |

<If it could not be measured: "**Estimated** result, benchmark pending" and the reason.>

## Risks and next steps
- <changes in behavior, ordering, concurrency, retained memory usage>
