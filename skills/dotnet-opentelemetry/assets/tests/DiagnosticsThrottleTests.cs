using Microsoft.Extensions.Time.Testing;
using MyApp.Observability.Diagnostics;

namespace MyApp.Observability.Tests;

public sealed class DiagnosticsThrottleTests
{
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public void ShouldReport_RepeatedEventWithinTheInterval_IsSuppressedAndCounted()
    {
        DiagnosticsThrottle throttle = new(_clock, TimeSpan.FromMinutes(1));

        Assert.True(throttle.ShouldReport("OpenTelemetry-Exporter", 4, out _));
        Assert.False(throttle.ShouldReport("OpenTelemetry-Exporter", 4, out _));
        Assert.False(throttle.ShouldReport("OpenTelemetry-Exporter", 4, out _));
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.True(throttle.ShouldReport("OpenTelemetry-Exporter", 4, out long suppressed));
        Assert.Equal(2, suppressed);
    }

    [Fact]
    public void ShouldReport_DifferentEvents_AreReportedIndependently()
    {
        DiagnosticsThrottle throttle = new(_clock, TimeSpan.FromMinutes(1));

        Assert.True(throttle.ShouldReport("OpenTelemetry-Exporter", 4, out _));
        Assert.True(throttle.ShouldReport("OpenTelemetry-Exporter", 5, out _));
        Assert.True(throttle.ShouldReport("OpenTelemetry-Sdk", 4, out _));
    }
}
