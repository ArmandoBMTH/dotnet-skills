using System.Diagnostics;
using MyApp.Observability.Sampling;
using OpenTelemetry.Trace;

namespace MyApp.Observability.Tests;

public sealed class ObservabilitySamplerTests
{
    [Fact]
    public void Create_UntrustedCallerChoosingLowTraceIds_CannotForceRecording()
    {
        // TraceIdRatioBasedSampler records every low trace id; the untrusted decision must not depend on it.
        ParentBasedSampler sampler = ObservabilitySampler.Create(ratio: 0.01, trustRemoteSampling: false);

        int recorded = CountRecorded(sampler, ActivityTraceFlags.Recorded, index => $"0000000000000001{index:x16}");

        Assert.InRange(recorded, 0, 50);
    }

    [Fact]
    public void Create_TrustedCallerThatSampled_IsAlwaysRecorded()
    {
        ParentBasedSampler sampler = ObservabilitySampler.Create(ratio: 0, trustRemoteSampling: true);

        Assert.Equal(1000, CountRecorded(sampler, ActivityTraceFlags.Recorded, _ => ActivityTraceId.CreateRandom().ToHexString()));
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(1.0, 1000)]
    public void Create_UntrustedCaller_FollowsTheRatioOnly(double ratio, int expected)
    {
        ParentBasedSampler sampler = ObservabilitySampler.Create(ratio, trustRemoteSampling: false);

        Assert.Equal(expected, CountRecorded(sampler, ActivityTraceFlags.Recorded, _ => ActivityTraceId.CreateRandom().ToHexString()));
    }

    [Theory]
    [InlineData(ActivityTraceFlags.Recorded, SamplingDecision.RecordAndSample)]
    [InlineData(ActivityTraceFlags.None, SamplingDecision.Drop)]
    public void Create_UntrustedConsumerOfARemoteParent_FollowsTheParentDecision(ActivityTraceFlags flags, SamplingDecision expected)
    {
        // A message consumer continues a trace its own service started: the producer's decision applies, at any ratio.
        ParentBasedSampler sampler = ObservabilitySampler.Create(ratio: 0, trustRemoteSampling: false);
        ActivityTraceId id = ActivityTraceId.CreateRandom();
        SamplingParameters parameters = new(new ActivityContext(id, ActivitySpanId.CreateRandom(), flags, isRemote: true), id, "process shipment", ActivityKind.Consumer);

        Assert.Equal(expected, sampler.ShouldSample(parameters).Decision);
    }

    private static int CountRecorded(Sampler sampler, ActivityTraceFlags flags, Func<int, string> traceId)
    {
        int recorded = 0;
        for (int index = 0; index < 1000; index++)
        {
            ActivityTraceId id = ActivityTraceId.CreateFromString(traceId(index).AsSpan());
            ActivityContext parent = new(id, ActivitySpanId.CreateRandom(), flags, isRemote: true);
            SamplingParameters parameters = new(parent, id, "POST /api/orders/{orderId}/shipments", ActivityKind.Server);
            if (sampler.ShouldSample(parameters).Decision == SamplingDecision.RecordAndSample)
            {
                recorded++;
            }
        }

        return recorded;
    }

    [Fact]
    public void Constructor_RatioOutOfRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RandomRatioSampler(1.5));
    }
}
