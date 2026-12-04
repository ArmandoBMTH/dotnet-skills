namespace MyApp.ServerSentEvents.Valkey;

/// <summary>
/// Configures the Valkey stream and notification channel that share the events of one stream across instances.
/// </summary>
public sealed class ValkeySseBackplaneOptions
{
    /// <summary>
    /// Gets or sets the key of the Valkey stream that stores the events in order, for example
    /// <c>orders-api:sse:orders</c>. Build it with the key naming rules of the application.
    /// </summary>
    public string StreamKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Pub/Sub channel that wakes the readers of every instance after a publish, for example
    /// <c>orders-api:sse:orders:notify</c>.
    /// </summary>
    public string NotificationChannel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the approximate number of entries the stream keeps (<c>XADD MAXLEN ~</c>). Make it at least the replay
    /// capacity of the hub and large enough to cover the longest time an instance may be unable to read. The default is
    /// 10000.
    /// </summary>
    public int MaxStreamLength { get; set; } = 10_000;

    /// <summary>
    /// Gets or sets how many recent entries an instance loads into its hub when it starts, so clients that reconnect to it
    /// can replay. The default is 1024.
    /// </summary>
    public int BackfillCount { get; set; } = 1024;

    /// <summary>
    /// Gets or sets how often an instance reads the stream when no notification arrives. Notifications are at most once,
    /// so this bounds the delay after a lost one. The default is 2 seconds.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the maximum size of the data of one entry, in UTF-8 bytes. Entries read back from Valkey are untrusted:
    /// larger ones are logged and skipped instead of being sent to every client. The default is 64 KiB.
    /// </summary>
    public int MaxEventBytes { get; set; } = 64 * 1024;

    /// <summary>
    /// Gets or sets the maximum number of entries read per command. The default is 256.
    /// </summary>
    public int ReadBatchSize { get; set; } = 256;
}
