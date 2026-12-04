using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// Publishes one module's pending outbox messages through <see cref="IEventBus"/>, oldest first. Several instances can run
/// it: each message is claimed with a conditional update before it is published. Delivery is at least once; consumers
/// are idempotent through their inbox. A failed message waits with exponential backoff and jitter; a message that cannot
/// be read (unknown type, invalid content) or that reaches <see cref="OutboxOptions.MaxAttempts"/> is dead-lettered.
/// </summary>
/// <typeparam name="TDbContext">The module's context.</typeparam>
/// <param name="scopeFactory">Creates the scope of each pass.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="options">The module's outbox settings (named by the context type).</param>
/// <param name="logger">The logger.</param>
public sealed partial class OutboxProcessor<TDbContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptionsMonitor<OutboxOptions> options,
    ILogger<OutboxProcessor<TDbContext>> logger) : BackgroundService, IOutboxProcessor
    where TDbContext : DbContext
{
    /// <summary>
    /// The activity source of outbox deliveries; add it to the traced sources (<c>dotnet-opentelemetry</c>).
    /// </summary>
    public const string ActivitySourceName = "EnterprisePlatform.Outbox";

    private static readonly ActivitySource s_activitySource = new(ActivitySourceName);
    private static readonly string s_optionsName = typeof(TDbContext).Name;

    /// <inheritdoc />
    /// <remarks>It also removes published messages and inbox records older than the retention.</remarks>
    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        OutboxOptions settings = options.Get(s_optionsName);
        AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            TDbContext db = scope.ServiceProvider.GetRequiredService<TDbContext>();
            IEventBus bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
            DbSet<OutboxMessage> messages = db.Set<OutboxMessage>();
            DateTimeOffset passStarted = timeProvider.GetUtcNow();

            List<Guid> candidates = await messages
                .Where(message => message.ProcessedAt == null && message.Attempts < settings.MaxAttempts
                    && (message.NextAttemptAt == null || message.NextAttemptAt <= passStarted)
                    && (message.LockedUntil == null || message.LockedUntil < passStarted))
                .OrderBy(message => message.OccurredAt)
                .Take(settings.BatchSize)
                .Select(message => message.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            int published = 0;
            foreach (Guid id in candidates)
            {
                // Claim it with a lease from now (not from the start of the pass): only one instance updates a free row.
                DateTimeOffset now = timeProvider.GetUtcNow();
                DateTimeOffset lockedUntil = now + settings.LockDuration;
                int claimed = await messages
                    .Where(message => message.Id == id && message.ProcessedAt == null && (message.LockedUntil == null || message.LockedUntil < now))
                    .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.LockedUntil, lockedUntil), cancellationToken)
                    .ConfigureAwait(false);
                if (claimed == 0)
                {
                    continue;
                }

                OutboxMessage message = await messages.AsNoTracking().SingleAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);
                IIntegrationEvent integrationEvent;
                try
                {
                    integrationEvent = message.ToEvent();
                }
                catch (Exception exception) when (exception is InvalidOperationException or JsonException or NotSupportedException)
                {
                    // Retrying cannot fix content that does not deserialize: dead-letter it at once.
                    await FailAsync(messages, message, exception, settings.MaxAttempts, nextAttemptAt: null, cancellationToken).ConfigureAwait(false);
                    LogDeadLettered(logger, exception, message.Type, id);
                    continue;
                }

                try
                {
                    using Activity? activity = StartDelivery(message);
                    await bus.PublishAsync(integrationEvent, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    int attempts = message.Attempts + 1;
                    await FailAsync(messages, message, exception, attempts, timeProvider.GetUtcNow() + Backoff(settings, attempts), cancellationToken).ConfigureAwait(false);
                    LogPublishFailed(logger, exception, message.Type, id, attempts);
                    continue;
                }

                DateTimeOffset processedAt = timeProvider.GetUtcNow();
                await messages
                    .Where(item => item.Id == id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ProcessedAt, processedAt).SetProperty(item => item.Error, (string?)null), cancellationToken)
                    .ConfigureAwait(false);
                published++;
            }

            DateTimeOffset expired = passStarted - settings.Retention;
            await messages.Where(item => item.ProcessedAt != null && item.ProcessedAt < expired).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await db.Set<InboxMessage>().Where(item => item.ProcessedAt < expired).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            return published;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        OutboxOptions settings = options.Get(s_optionsName);
        if (!settings.Enabled)
        {
            return;
        }

        using PeriodicTimer timer = new(settings.PollingInterval, timeProvider);
        do
        {
            try
            {
                await ProcessBatchAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A database outage: log and try again at the next tick (dotnet-resilience backs off instead).
                LogPassFailed(logger, exception, s_optionsName);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    // Exponential backoff capped at RetryMaxDelay, with ±20% jitter so failed messages do not retry in step.
    private static TimeSpan Backoff(OutboxOptions settings, int attempts)
    {
        double exponential = settings.RetryBaseDelay.TotalMilliseconds * Math.Pow(2, Math.Min(attempts - 1, 30));
        double capped = Math.Min(exponential, settings.RetryMaxDelay.TotalMilliseconds);
        double jitter = 0.8 + (RandomNumberGenerator.GetInt32(0, 401) / 1000.0);
        return TimeSpan.FromMilliseconds(capped * jitter);
    }

    private static async Task FailAsync(
        DbSet<OutboxMessage> messages,
        OutboxMessage message,
        Exception exception,
        int attempts,
        DateTimeOffset? nextAttemptAt,
        CancellationToken cancellationToken)
    {
        string error = $"{exception.GetType().Name}: {exception.Message}";
        error = error.Length > OutboxMessage.ErrorMaxLength ? error[..OutboxMessage.ErrorMaxLength] : error;
        await messages
            .Where(item => item.Id == message.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => item.Attempts, attempts)
                    .SetProperty(item => item.Error, error)
                    .SetProperty(item => item.NextAttemptAt, nextAttemptAt)
                    .SetProperty(item => item.LockedUntil, (DateTimeOffset?)null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // A new trace per delivery, linked to the request that produced the event (dotnet-opentelemetry, messaging).
    private static Activity? StartDelivery(OutboxMessage message)
    {
        ActivityLink[] links = ActivityContext.TryParse(message.TraceParent, traceState: null, isRemote: true, out ActivityContext producer) ? [new(producer)] : [];
        return s_activitySource.StartActivity(ActivityKind.Consumer, parentContext: default, links: links, name: "outbox publish " + message.Type);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing outbox message {MessageType} {MessageId} failed (attempt {Attempt})")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, string messageType, Guid messageId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageType} {MessageId} cannot be read and was dead-lettered")]
    private static partial void LogDeadLettered(ILogger logger, Exception exception, string messageType, Guid messageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The outbox pass of {Module} failed")]
    private static partial void LogPassFailed(ILogger logger, Exception exception, string module);
}
