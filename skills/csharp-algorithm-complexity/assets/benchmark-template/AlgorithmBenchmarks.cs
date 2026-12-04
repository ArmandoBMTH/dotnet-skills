using BenchmarkDotNet.Attributes;

namespace Benchmarks;

/// <summary>
/// Template that compares the current implementation (baseline) against the proposed one
/// across several input sizes. Replace the method bodies.
/// </summary>
[MemoryDiagnoser]
[HideColumns("Error", "StdDev", "RatioSD")]
public class AlgorithmBenchmarks
{
    private int[] _data = [];

    /// <summary>
    /// Gets or sets the input size.
    /// </summary>
    /// <remarks>
    /// A ×10 progression shows the growth curve. Limit the sizes if any variant is O(n²) or worse.
    /// </remarks>
    [Params(100, 1_000, 10_000)]
    public int N { get; set; }

    /// <summary>
    /// Builds the input data for the current size.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        // A fixed seed makes the runs comparable; this randomness is not security related (CA5394, an error under the
        // security baseline of dotnet-owasp-security).
#pragma warning disable CA5394
        var random = new Random(42);
        _data = new int[N];
        for (int i = 0; i < _data.Length; i++)
        {
            _data[i] = random.Next(0, N * 2);
        }
#pragma warning restore CA5394
    }

    /// <summary>
    /// Runs the current implementation: Θ(n²) time, O(1) extra memory.
    /// </summary>
    /// <returns><see langword="true"/> if the data contains a duplicate; otherwise, <see langword="false"/>.</returns>
    [Benchmark(Baseline = true)]
    public bool Current()
    {
        for (int i = 0; i < _data.Length; i++)
        {
            for (int j = i + 1; j < _data.Length; j++)
            {
                if (_data[i] == _data[j])
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Runs the proposed implementation: O(n) average time, O(n) extra memory.
    /// </summary>
    /// <returns><see langword="true"/> if the data contains a duplicate; otherwise, <see langword="false"/>.</returns>
    [Benchmark]
    public bool Proposed()
    {
        var seen = new HashSet<int>(_data.Length);
        foreach (int value in _data)
        {
            if (!seen.Add(value))
            {
                return true;
            }
        }

        return false;
    }
}
