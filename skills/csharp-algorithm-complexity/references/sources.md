# Sources

Consulted in December 2026. The APIs and analysis rules cited in the skill were
verified by building with the .NET 10.0.404 SDK (runtime 10.0.15).

## Skill structure
- [Extend Claude with skills — Claude Code Docs](https://code.claude.com/docs/en/skills)
- [Skill authoring best practices — Claude Docs](https://platform.claude.com/docs/en/agents-and-tools/agent-skills/best-practices)

## .NET 10 and C# 14 (Microsoft Learn / .NET Blog)
- [What's new in the .NET 10 runtime](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/runtime) — JIT: devirtualization, stack allocation, escape analysis, loops.
- [What's new in .NET 10 libraries](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/libraries) — `OrderedDictionary`, ZIP, JSON, Tensors.
- [What's new in C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14) — extension members, `field`, span conversions.
- [C# compiler breaking changes since C# 13](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/breaking-changes/compiler%20breaking%20changes%20-%20dotnet%2010) — changes in overload resolution due to spans.
- [Announcing .NET 10](https://devblogs.microsoft.com/dotnet/announcing-dotnet-10/)
- [Performance Improvements in .NET 10 — Stephen Toub](https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-10/) — benchmarks of every runtime and library improvement.

## Collections and memory
- [Collections and data structures](https://learn.microsoft.com/en-us/dotnet/standard/collections/) — mutable vs immutable complexity table.
- [Selecting a collection class](https://learn.microsoft.com/en-us/dotnet/standard/collections/selecting-a-collection-class)
- [System.Collections.Frozen namespace](https://learn.microsoft.com/en-us/dotnet/api/system.collections.frozen)
- [PriorityQueue<TElement,TPriority>](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.priorityqueue-2)
- [Memory<T> and Span<T> usage guidelines](https://learn.microsoft.com/en-us/dotnet/standard/memory-and-spans/memory-t-usage-guidelines)
- [ArrayPool<T>](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1)
- [SearchValues<T>](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.searchvalues-1)
- [CollectionsMarshal](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal)

## Garbage collector and compilation
- [Runtime configuration options for garbage collection](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector) — Server/Workstation, DATAS, ConserveMemory, HeapHardLimit, LOHThreshold.
- [Fundamentals of garbage collection](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/fundamentals)
- [Large object heap](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)
- [Native AOT deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
- [ReadyToRun compilation](https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run)

## Static analysis
- [Performance rules (CA18xx)](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/performance-warnings)
- [Code analysis configuration: AnalysisLevel / AnalysisMode](https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props#code-analysis-properties)

## Measurement and diagnostics
- [BenchmarkDotNet](https://benchmarkdotnet.org/) — official documentation; [NuGet 0.15.8](https://www.nuget.org/packages/BenchmarkDotNet) (latest stable at the time of writing).
- [dotnet-counters](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-counters)
- [dotnet-trace](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-trace)
- [dotnet-gcdump](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-gcdump)

## Community
- [Pro .NET Memory Management, 2nd ed. — Konrad Kokosa](https://prodotnetmemory.com/) — reference on GC and memory in .NET.
- [Writing High-Performance .NET Code — Ben Watson](https://www.writinghighperf.net/)
- [dotnet/performance](https://github.com/dotnet/performance) — official benchmarks from the .NET team.

## Algorithms
- Cormen, Leiserson, Rivest, Stein. *Introduction to Algorithms*, 4th ed. (MIT Press, 2022) — asymptotic notation, master theorem, amortized analysis.
