using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using OpenTelemetry.Trace;

namespace MyApp.Observability.Sampling;

/// <summary>
/// Builds the head sampler of a service: parent-based, with a ratio for new traces and, for services that face the
/// internet, a decision for incoming requests that the caller cannot influence.
/// </summary>
public static class ObservabilitySampler
{
    /// <summary>
    /// Creates the sampler.
    /// </summary>
    /// <remarks>
    /// <see cref="TraceIdRatioBasedSampler"/> decides from the trace identifier, which the caller chooses in its
    /// <c>traceparent</c>: a client that sends low trace identifiers would be recorded every time. When remote sampling is
    /// not trusted, the server span of an incoming request is therefore decided at random (<see cref="RandomRatioSampler"/>);
    /// other spans with a remote parent (message consumers, outbox dispatchers) follow the parent's flag, so a trace stays
    /// complete from the request to its consumers.
    /// </remarks>
    /// <param name="ratio">The fraction of new traces (and untrusted incoming requests) recorded, from 0 to 1.</param>
    /// <param name="trustRemoteSampling">Whether the sampled flag of an incoming request's <c>traceparent</c> is honored.</param>
    /// <returns>The sampler.</returns>
    public static ParentBasedSampler Create(double ratio, bool trustRemoteSampling)
    {
        Sampler root = new TraceIdRatioBasedSampler(ratio);
        if (trustRemoteSampling)
        {
            return new ParentBasedSampler(root);
        }

        RandomRatioSampler random = new(ratio);
        return new ParentBasedSampler(
            root,
            remoteParentSampled: new UntrustedServerSampler(random, parentSampled: true),
            remoteParentNotSampled: new UntrustedServerSampler(random, parentSampled: false));
    }

    // Server spans of incoming requests: random decision. Any other kind (consumers, internal work): the parent's flag.
    private sealed class UntrustedServerSampler(RandomRatioSampler random, bool parentSampled) : Sampler
    {
        private static readonly SamplingResult s_record = new(SamplingDecision.RecordAndSample);
        private static readonly SamplingResult s_drop = new(SamplingDecision.Drop);

        public override SamplingResult ShouldSample(in SamplingParameters samplingParameters)
        {
            if (samplingParameters.Kind == ActivityKind.Server)
            {
                return random.ShouldSample(samplingParameters);
            }

            return parentSampled ? s_record : s_drop;
        }
    }
}

/// <summary>
/// Records a span with a fixed probability drawn at random, independent of the trace identifier.
/// </summary>
public sealed class RandomRatioSampler : Sampler
{
    private const int Scale = 1_000_000;
    private readonly int _threshold;

    /// <summary>
    /// Initializes a new instance of the <see cref="RandomRatioSampler"/> class.
    /// </summary>
    /// <param name="ratio">The probability of recording, from 0 to 1.</param>
    public RandomRatioSampler(double ratio)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ratio, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ratio, 1.0);
        _threshold = (int)Math.Round(ratio * Scale);
        Description = $"RandomRatioSampler{{{ratio.ToString(CultureInfo.InvariantCulture)}}}";
    }

    /// <inheritdoc />
    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters) =>
        new(_threshold > 0 && RandomNumberGenerator.GetInt32(Scale) < _threshold
            ? SamplingDecision.RecordAndSample
            : SamplingDecision.Drop);
}
