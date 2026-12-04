using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using Microsoft.EntityFrameworkCore;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// Runs a handler once per event: skips events already in the consuming module's inbox, and saves the inbox record in the
/// same transaction as the handler's changes (the handler saves through its module's unit of work, which shares this
/// context). The guarantee holds when the handler saves at most once; a handler that must save more than once uses one
/// transaction (<c>ExecuteInTransactionAsync</c>).
/// </summary>
/// <typeparam name="TEvent">The integration event.</typeparam>
/// <typeparam name="THandler">The module's handler.</typeparam>
/// <typeparam name="TDbContext">The consuming module's context.</typeparam>
/// <param name="inner">The handler.</param>
/// <param name="db">The consuming module's context.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class InboxHandlerDecorator<TEvent, THandler, TDbContext>(THandler inner, TDbContext db, TimeProvider timeProvider) : IEventHandler<TEvent>
    where TEvent : IIntegrationEvent
    where THandler : IEventHandler<TEvent>
    where TDbContext : DbContext
{
    private static readonly string s_handler = typeof(THandler).FullName!;

    /// <inheritdoc />
    public async Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (await IsProcessedAsync(integrationEvent.Id, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        db.Set<InboxMessage>().Add(new InboxMessage(integrationEvent.Id, s_handler, timeProvider.GetUtcNow()));
        try
        {
            await inner.HandleAsync(integrationEvent, cancellationToken).ConfigureAwait(false);

            // A handler that changed nothing still records the event.
            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A concurrent delivery of the same event may have committed first (the inbox key rejected this one): its
            // changes stand, these are discarded. Any other failure goes back to the outbox, which retries the event.
            if (!await WonByAnotherDeliveryAsync(integrationEvent.Id, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }
        }
    }

    private Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        db.Set<InboxMessage>().AnyAsync(message => message.EventId == eventId && message.Handler == s_handler, cancellationToken);

    private Task<bool> WonByAnotherDeliveryAsync(Guid eventId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        return IsProcessedAsync(eventId, cancellationToken);
    }
}
