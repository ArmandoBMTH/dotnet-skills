namespace MyApp.ServerSentEvents.Client;

/// <summary>
/// Configures how <see cref="SseClient"/> reads, bounds and reconnects a server-sent event stream.
/// </summary>
public sealed class SseClientOptions
{
    /// <summary>
    /// Gets or sets the maximum size of one event in bytes. The default is 64 KiB.
    /// </summary>
    public int MaxEventBytes { get; set; } = 64 * 1024;

    /// <summary>
    /// Gets or sets how long the stream may stay silent before the client assumes the connection is dead and reconnects.
    /// Make it two to three times the server heartbeat interval. The default is 45 seconds.
    /// </summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Gets or sets the delay before reconnecting until the server sends a <c>retry</c> field. The default is 3 seconds.
    /// </summary>
    public TimeSpan ReconnectionDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Gets or sets the maximum delay between failed attempts; the delay doubles after each consecutive failure. The default
    /// is 1 minute.
    /// </summary>
    public TimeSpan MaxReconnectionDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets the event types that are consumed by the client and not returned to the caller. The default contains
    /// <c>heartbeat</c>.
    /// </summary>
    public ISet<string> IgnoredEventTypes { get; } = new HashSet<string>(StringComparer.Ordinal) { "heartbeat" };
}
