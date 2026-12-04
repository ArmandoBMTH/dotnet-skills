namespace MyApp.ServerSentEvents;

/// <summary>
/// Configures the memory bounds and the control events of an <see cref="SseEventHub"/>.
/// </summary>
public sealed class SseEventHubOptions
{
    /// <summary>
    /// Gets or sets how many recent events the hub keeps to replay after a reconnection. Memory grows with this value times
    /// the average event size; a client that was away longer receives the <see cref="ResetEventType"/> event. The default is
    /// 1024.
    /// </summary>
    public int ReplayCapacity { get; set; } = 1024;

    /// <summary>
    /// Gets or sets how many events can wait for one slow subscriber. When the buffer is full the hub ends that
    /// subscriber's stream instead of growing memory; the client reconnects and replays what it missed. The default is 256.
    /// </summary>
    public int SubscriberBufferCapacity { get; set; } = 256;

    /// <summary>
    /// Gets or sets the event type sent first to a client that connects without a position, carrying the current position
    /// as its identifier. The default is <c>ready</c>.
    /// </summary>
    public string ReadyEventType { get; set; } = "ready";

    /// <summary>
    /// Gets or sets the event type sent when the requested position is no longer in the replay window or is unknown: the
    /// client must reload its state. The default is <c>reset</c>.
    /// </summary>
    public string ResetEventType { get; set; } = "reset";

    /// <summary>
    /// Gets or sets an optional ordering of identifiers: returns <see langword="true"/> when the first identifier is
    /// positioned after the second, and <see langword="false"/> when it is not or the identifiers are not comparable. With
    /// it, a client that reconnects with a position this instance has not reached yet (issued by a faster instance) skips the
    /// events it already has instead of receiving the reset event. <c>AddValkeySseBackplane</c> sets it for stream
    /// identifiers. The default is <see langword="null"/>.
    /// </summary>
    public Func<string, string, bool>? IsAfter { get; set; }
}
