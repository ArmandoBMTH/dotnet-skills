using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace MyApp.Results.Benchmarks;

/// <summary>
/// Compares the cost of reporting an expected failure with an exception against returning a result,
/// at several call depths, and the overhead of a result on the success path.
/// </summary>
/// <remarks>
/// Run it with <c>dotnet run -c Release -- --filter "*FailureCost*"</c>. The baseline is the
/// plain value on the success path.
/// </remarks>
[MemoryDiagnoser]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
    Justification = "Benchmark names follow the Category_Variant convention so that the report rows group by category.")]
public class FailureCostBenchmark
{
    private static readonly Error s_notFound = Error.NotFound("Order.NotFound", "The order does not exist.");

    // An instance field rather than a constant, so that the JIT cannot fold the failure branch away.
    private readonly int _id = -1;

    /// <summary>
    /// Throws the failure one call deep and catches it.
    /// </summary>
    /// <returns>Zero when the failure was caught.</returns>
    [Benchmark]
    public int Exception_Depth1()
    {
        try
        {
            return ThrowAt(_id, 1);
        }
        catch (OrderNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Throws the failure five calls deep and catches it.
    /// </summary>
    /// <returns>Zero when the failure was caught.</returns>
    [Benchmark]
    public int Exception_Depth5()
    {
        try
        {
            return ThrowAt(_id, 5);
        }
        catch (OrderNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Returns the failure as a result propagated one call deep.
    /// </summary>
    /// <returns>Zero when the result is a failure.</returns>
    [Benchmark]
    public int Result_Depth1() => FailAt(_id, 1).IsFailure ? 0 : 1;

    /// <summary>
    /// Returns the failure as a result propagated five calls deep.
    /// </summary>
    /// <returns>Zero when the result is a failure.</returns>
    [Benchmark]
    public int Result_Depth5() => FailAt(_id, 5).IsFailure ? 0 : 1;

    /// <summary>
    /// Returns a plain value on the success path, as the reference for the result overhead.
    /// </summary>
    /// <returns>The identifier.</returns>
    [Benchmark(Baseline = true)]
    public int Success_Plain() => Plain(-_id);

    /// <summary>
    /// Returns a successful result propagated five calls deep.
    /// </summary>
    /// <returns>The identifier.</returns>
    [Benchmark]
    public int Success_Result() => FailAt(-_id, 5).Value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ThrowAt(int id, int depth) =>
        depth > 1 ? ThrowAt(id, depth - 1) : id > 0 ? id : throw new OrderNotFoundException("The order does not exist.");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Result<int> FailAt(int id, int depth)
    {
        if (depth > 1)
        {
            Result<int> inner = FailAt(id, depth - 1);
            return inner.IsSuccess ? inner.Value : Result<int>.Failure(inner.Errors);
        }

        return id > 0 ? id : s_notFound;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Plain(int id) => id;
}
