namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Settings of a module's <see cref="OutboxProcessor{TDbContext}"/>.
/// </summary>
public sealed class OutboxOptions
{
    /// <summary>
    /// Gets or sets how often pending messages are read. Defaults to 2 seconds.
    /// </summary>
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets how many messages one pass reads. Defaults to 50.
    /// </summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>
    /// Gets or sets how long an instance holds a message while publishing it. Defaults to 1 minute.
    /// </summary>
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets or sets a value indicating whether the background processor runs. Defaults to <see langword="true"/>; tests
    /// turn it off and publish on demand (<see cref="IOutboxProcessor"/>).
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the delay before the first retry of a failed message; it doubles per attempt, with jitter. Defaults to
    /// 5 seconds.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the longest delay between retries. Defaults to 10 minutes.
    /// </summary>
    public TimeSpan RetryMaxDelay { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets after how many failures a message stops being retried and needs an operator. Defaults to 10.
    /// </summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>
    /// Gets or sets how long published messages and inbox records are kept. Defaults to 7 days, above the longest
    /// redelivery window.
    /// </summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);
}
