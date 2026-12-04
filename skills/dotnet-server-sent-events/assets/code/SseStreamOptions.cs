namespace MyApp.ServerSentEvents;

/// <summary>
/// Configures how long a server-sent event connection lives and how it stays alive through proxies.
/// </summary>
public sealed class SseStreamOptions
{
    /// <summary>
    /// Gets or sets how long a stream may stay silent before a heartbeat event is sent. Keep it below the idle timeout of
    /// every proxy and load balancer on the path, and below the idle timeout of the clients. The default is 15 seconds.
    /// </summary>
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Gets or sets the event type of heartbeats. Browser <c>onmessage</c> handlers ignore it; .NET clients filter it out.
    /// The default is <c>heartbeat</c>.
    /// </summary>
    public string HeartbeatEventType { get; set; } = "heartbeat";

    /// <summary>
    /// Gets or sets the maximum lifetime of one connection. When it ends, the stream completes normally and the client
    /// reconnects, which re-runs authentication and authorization and rebalances clients across instances. Use
    /// <see cref="Timeout.InfiniteTimeSpan"/> for no limit; finite values cannot exceed about 49 days. The default is 30
    /// minutes.
    /// </summary>
    public TimeSpan MaxConnectionLifetime { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Gets or sets the base reconnection delay sent to the client in the <c>retry</c> field of the first event. The
    /// default is 3 seconds.
    /// </summary>
    public TimeSpan ReconnectionDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Gets or sets the random extra delay added per connection to <see cref="ReconnectionDelay"/>, so the clients of an
    /// instance that stops do not all reconnect at the same moment. The default is 5 seconds.
    /// </summary>
    public TimeSpan ReconnectionJitter { get; set; } = TimeSpan.FromSeconds(5);
}
