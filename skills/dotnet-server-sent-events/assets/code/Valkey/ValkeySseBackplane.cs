using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace MyApp.ServerSentEvents.Valkey;

/// <summary>
/// Shares the events of one stream across every instance of the application through a Valkey stream: publishers append to
/// the stream, and each instance reads it in order and feeds its local <see cref="SseEventHub"/>.
/// </summary>
/// <remarks>
/// <para>
/// The Valkey stream is the ordered log and assigns the event identifiers, so the same identifier means the same position
/// on every instance and a client can reconnect to any instance with its <c>Last-Event-ID</c>. Pub/Sub only wakes the
/// readers; it carries no data, so a lost notification (Pub/Sub is at most once) only delays delivery until the next poll.
/// </para>
/// <para>
/// When this backplane is used, publish only through <see cref="PublishAsync"/>, never directly to the hub. If entries are
/// removed before this instance reads them (trimmed by <see cref="ValkeySseBackplaneOptions.MaxStreamLength"/>, deleted, or
/// the key evicted), the reader detects it and invalidates the hub, so clients reload their state instead of missing
/// events silently.
/// </para>
/// <para>
/// The instance is not ready (<see cref="IsReady"/>, and the health check) until the first read of the stream succeeds;
/// route new streams elsewhere until then. Later Valkey outages are retried with backoff and do not stop the application.
/// </para>
/// </remarks>
/// <param name="connection">The shared connection to Valkey.</param>
/// <param name="hub">The hub of this stream in this instance.</param>
/// <param name="options">The stream key, channel and limits.</param>
/// <param name="timeProvider">The clock for polling and retries.</param>
/// <param name="logger">The logger.</param>
public sealed partial class ValkeySseBackplane(
    IConnectionMultiplexer connection,
    SseEventHub hub,
    ValkeySseBackplaneOptions options,
    TimeProvider timeProvider,
    ILogger<ValkeySseBackplane> logger) : BackgroundService, IHealthCheck
{
    private const string TypeField = "t";
    private const string DataField = "d";
    private const string AudienceField = "a";
    private const string StreamStart = "0-0";

    private readonly Channel<bool> _wakeUp = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        // audit-sse: ignore SSE002 (a wake-up signal: one pending signal is enough, extra ones carry no data).
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    private Task<bool>? _pendingWakeUp;
    private string? _lastId;
    private volatile bool _isReady;

    /// <summary>
    /// Gets a value indicating whether this instance has read the stream at least once since it started.
    /// </summary>
    public bool IsReady => _isReady;

    /// <summary>
    /// Appends an event to the shared stream and wakes the readers of every instance.
    /// </summary>
    /// <param name="type">The event type; no line breaks.</param>
    /// <param name="data">The serialized payload; at most <see cref="ValkeySseBackplaneOptions.MaxEventBytes"/> UTF-8 bytes.</param>
    /// <param name="audience">The audience key, or <see langword="null"/> for every subscriber.</param>
    /// <param name="cancellationToken">Checked before the commands are sent; a command already sent cannot be canceled.</param>
    /// <returns>The identifier assigned by Valkey, which is also the event identifier.</returns>
    public async Task<string> PublishAsync(string type, string data, string? audience = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(type);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Encoding.UTF8.GetByteCount(data), options.MaxEventBytes, nameof(data));
        if (type.AsSpan().ContainsAny('\r', '\n', '\0'))
        {
            throw new ArgumentException("The event type cannot contain line breaks or NUL characters.", nameof(type));
        }

        cancellationToken.ThrowIfCancellationRequested();
        RedisValue id = await connection.GetDatabase().StreamAddAsync(
            options.StreamKey,
            [new NameValueEntry(TypeField, type), new NameValueEntry(DataField, data), new NameValueEntry(AudienceField, audience ?? string.Empty)],
            maxLength: options.MaxStreamLength,
            useApproximateMaxLength: true).ConfigureAwait(false);
        await connection.GetSubscriber()
            .PublishAsync(RedisChannel.Literal(options.NotificationChannel), RedisValue.EmptyString, CommandFlags.FireAndForget)
            .ConfigureAwait(false);
        return id.ToString();
    }

    /// <summary>
    /// Reports whether this instance has caught up with the stream since it started, for a readiness probe.
    /// </summary>
    /// <param name="context">The health check context.</param>
    /// <param name="cancellationToken">Not used: the check reads a flag.</param>
    /// <returns>Healthy when ready; otherwise the failure status of the registration.</returns>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Task.FromResult(_isReady
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "The event stream has not been read from Valkey yet."));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.StreamKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.NotificationChannel);
        bool subscribed = false;
        int consecutiveFailures = 0;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!subscribed)
                    {
                        await connection.GetSubscriber()
                            .SubscribeAsync(RedisChannel.Literal(options.NotificationChannel), (_, _) => _wakeUp.Writer.TryWrite(true))
                            .ConfigureAwait(false);
                        subscribed = true;
                    }

                    if (_lastId is null)
                    {
                        _lastId = await BackfillAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        await DetectRemovedEntriesAsync().ConfigureAwait(false);
                    }

                    _lastId = await ReadNewEntriesAsync(_lastId).ConfigureAwait(false);

                    // Ready stays true during later outages: failing readiness on every instance would take the API down.
                    _isReady = true;
                    consecutiveFailures = 0;
                    await WaitForWakeUpAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is RedisException or TimeoutException)
                {
                    // RedisTimeoutException derives from TimeoutException, not from RedisException.
                    consecutiveFailures++;
                    TimeSpan delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(consecutiveFailures, 5))));
                    LogReadFailed(logger, options.StreamKey, delay.TotalMilliseconds, exception);
                    await Task.Delay(delay, timeProvider, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
        finally
        {
            if (subscribed)
            {
                try
                {
                    await connection.GetSubscriber().UnsubscribeAsync(RedisChannel.Literal(options.NotificationChannel)).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is RedisException or TimeoutException)
                {
                    LogUnsubscribeFailed(logger, options.NotificationChannel, exception);
                }
            }
        }
    }

    private async Task<string> BackfillAsync()
    {
        StreamEntry[] recent = await connection.GetDatabase()
            .StreamRangeAsync(options.StreamKey, "-", "+", options.BackfillCount, Order.Descending)
            .ConfigureAwait(false);
        if (recent.Length == 0)
        {
            return StreamStart;
        }

        // Past events fill the replay window but are not delivered to clients already connected: they are not new.
        List<SseEvent> events = new(recent.Length);
        for (int index = recent.Length - 1; index >= 0; index--)
        {
            if (ToEvent(recent[index]) is SseEvent sseEvent)
            {
                events.Add(sseEvent);
            }
        }

        hub.Preload(events);
        return recent[0].Id.ToString();
    }

    private async Task DetectRemovedEntriesAsync()
    {
        RedisResult info;
        try
        {
            info = await connection.GetDatabase().ExecuteAsync("XINFO", "STREAM", (RedisKey)options.StreamKey).ConfigureAwait(false);
        }
        catch (RedisServerException exception) when (exception.Message.Contains("no such key", StringComparison.OrdinalIgnoreCase))
        {
            // The key was deleted or evicted after this instance read from it.
            if (_lastId != StreamStart)
            {
                LogEntriesRemoved(logger, options.StreamKey);
                hub.Invalidate();
                _lastId = StreamStart;
            }

            return;
        }

        // Valkey reports the newest entry removed by trimming or deletion: anything newer than what this instance read is lost.
        if (info.ToDictionary().TryGetValue("max-deleted-entry-id", out RedisResult? maxDeleted)
            && ValkeyStreamId.IsAfter(maxDeleted.ToString(), _lastId!))
        {
            LogEntriesRemoved(logger, options.StreamKey);
            hub.Invalidate();
            _lastId = maxDeleted.ToString();
        }
    }

    private async Task<string> ReadNewEntriesAsync(string lastId)
    {
        IDatabase database = connection.GetDatabase();
        while (true)
        {
            // "(" makes the start exclusive: only entries after the last one read.
            StreamEntry[] entries = await database
                .StreamRangeAsync(options.StreamKey, "(" + lastId, "+", options.ReadBatchSize, Order.Ascending)
                .ConfigureAwait(false);
            foreach (StreamEntry entry in entries)
            {
                if (ToEvent(entry) is SseEvent sseEvent)
                {
                    hub.Publish(sseEvent);
                }

                lastId = entry.Id.ToString();
            }

            if (entries.Length < options.ReadBatchSize)
            {
                return lastId;
            }
        }
    }

    private SseEvent? ToEvent(StreamEntry entry)
    {
        RedisValue type = entry[TypeField];
        RedisValue data = entry[DataField];
        if (type.IsNullOrEmpty || data.IsNull || data.Length() > options.MaxEventBytes
            || type.ToString().AsSpan().ContainsAny('\r', '\n', '\0'))
        {
            // Entries come from outside this process: an invalid one is skipped, never allowed to stop the reader.
            LogInvalidEntry(logger, options.StreamKey, entry.Id.ToString());
            return null;
        }

        string audience = entry[AudienceField].ToString();
        return new SseEvent(entry.Id.ToString(), type.ToString(), data.ToString(), audience.Length == 0 ? null : audience);
    }

    private async Task WaitForWakeUpAsync(CancellationToken stoppingToken)
    {
        // One pending wait is reused across polls, so silent periods do not accumulate waiters.
        _pendingWakeUp ??= _wakeUp.Reader.WaitToReadAsync(stoppingToken).AsTask();
        try
        {
            await _pendingWakeUp.WaitAsync(options.PollInterval, timeProvider, stoppingToken).ConfigureAwait(false);
            _pendingWakeUp = null;
            _wakeUp.Reader.TryRead(out _);
        }
        catch (TimeoutException)
        {
            // No notification: poll anyway, in case one was lost.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the event stream {StreamKey} failed; retrying in {DelayMilliseconds} ms.")]
    private static partial void LogReadFailed(ILogger logger, string streamKey, double delayMilliseconds, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Entries of the event stream {StreamKey} were removed before this instance read them; clients will reload their state.")]
    private static partial void LogEntriesRemoved(ILogger logger, string streamKey);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unsubscribing from {Channel} failed while stopping.")]
    private static partial void LogUnsubscribeFailed(ILogger logger, string channel, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the invalid entry {EntryId} of the event stream {StreamKey}.")]
    private static partial void LogInvalidEntry(ILogger logger, string streamKey, string entryId);
}
