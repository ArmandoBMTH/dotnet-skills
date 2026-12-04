using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace MyApp.ServerSentEvents;

/// <summary>
/// Publishes the state of every registered <see cref="SseEventHub"/> as metrics: connected subscribers and subscribers
/// disconnected for being slow, tagged with the stream name.
/// </summary>
public sealed class SseMetrics
{
    /// <summary>
    /// The meter name to enable in OpenTelemetry (<c>AddMeter</c>).
    /// </summary>
    public const string MeterName = "MyApp.ServerSentEvents";

    private readonly ConcurrentDictionary<string, SseEventHub> _hubs = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="SseMetrics"/> class.
    /// </summary>
    /// <param name="meterFactory">The meter factory of the host.</param>
    public SseMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        Meter meter = meterFactory.Create(MeterName);
        meter.CreateObservableUpDownCounter(
            "myapp.sse.subscribers",
            () => _hubs.Select(hub => new Measurement<int>(hub.Value.SubscriberCount, new KeyValuePair<string, object?>("sse.stream", hub.Key))),
            unit: "{subscriber}",
            description: "Connected server-sent event subscribers.");
        meter.CreateObservableCounter(
            "myapp.sse.overflow_disconnects",
            () => _hubs.Select(hub => new Measurement<long>(hub.Value.OverflowCount, new KeyValuePair<string, object?>("sse.stream", hub.Key))),
            unit: "{subscriber}",
            description: "Subscribers disconnected because their buffer was full.");
    }

    internal void Track(string streamName, SseEventHub hub) => _hubs[streamName] = hub;
}
