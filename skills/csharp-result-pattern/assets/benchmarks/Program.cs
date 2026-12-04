using BenchmarkDotNet.Running;

namespace MyApp.Results.Benchmarks;

internal static class Program
{
    private static void Main(string[] args) => BenchmarkRunner.Run<FailureCostBenchmark>(args: args);
}
