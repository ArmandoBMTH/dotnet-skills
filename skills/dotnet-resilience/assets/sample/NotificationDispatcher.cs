using Microsoft.EntityFrameworkCore;
using MyApp.Resilience.Workers;
using Polly;
using Polly.Registry;

namespace Sample.Orders;

/// <summary>
/// Sends notifications through an external service (a mail server or messaging SDK).
/// </summary>
public interface INotificationSender
{
    /// <summary>
    /// Sends one notification. The notification identifier lets the service discard a repeated send.
    /// </summary>
    /// <param name="notificationId">The notification identifier.</param>
    /// <param name="orderId">The order it is about.</param>
    /// <param name="cancellationToken">A token to cancel the send.</param>
    /// <returns>A task that completes when the service accepted the notification.</returns>
    Task SendAsync(Guid notificationId, Guid orderId, CancellationToken cancellationToken);
}

/// <summary>
/// A stand-in sender that only logs.
/// </summary>
/// <param name="logger">The logger.</param>
public sealed partial class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    /// <inheritdoc />
    public Task SendAsync(Guid notificationId, Guid orderId, CancellationToken cancellationToken)
    {
        LogSent(logger, notificationId, orderId);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Notification {NotificationId} for order {OrderId} sent")]
    private static partial void LogSent(ILogger logger, Guid notificationId, Guid orderId);
}

/// <summary>
/// Sends pending notifications in batches. Each send goes through the <c>notifications</c> pipeline; when the sender
/// stays unavailable, the iteration fails and the worker backs off instead of stopping the application.
/// </summary>
/// <param name="scopeFactory">Creates a scope (and a database context) per batch.</param>
/// <param name="pipelines">The registered resilience pipelines.</param>
/// <param name="sender">The external sender.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed class NotificationDispatcher(
    IServiceScopeFactory scopeFactory,
    ResiliencePipelineProvider<string> pipelines,
    INotificationSender sender,
    TimeProvider timeProvider,
    ILogger<NotificationDispatcher> logger) : ResilientBackgroundService(timeProvider, logger)
{
    /// <summary>
    /// The name of the resilience pipeline of the sender.
    /// </summary>
    public const string PipelineName = "notifications";

    private const int BatchSize = 20;
    private readonly ResiliencePipeline _pipeline = pipelines.GetPipeline(PipelineName);

    /// <inheritdoc />
    protected override TimeSpan IdleDelay => TimeSpan.FromSeconds(2);

    /// <inheritdoc />
    protected override async Task<bool> ExecuteOnceAsync(CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        OrdersDbContext db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();

        List<PendingNotification> batch = await db.PendingNotifications
            .Where(notification => notification.SentAt == null)
            .OrderBy(notification => notification.Id)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        foreach (PendingNotification notification in batch)
        {
            await _pipeline.ExecuteAsync(
                static async (state, token) => await state.Sender.SendAsync(state.Notification.Id, state.Notification.OrderId, token),
                (Sender: sender, Notification: notification),
                stoppingToken);

            // Marked one by one: a failure later in the batch does not resend the ones already delivered.
            notification.SentAt = TimeProvider.GetUtcNow();
            await db.SaveChangesAsync(stoppingToken);
        }

        return batch.Count == BatchSize;
    }
}
