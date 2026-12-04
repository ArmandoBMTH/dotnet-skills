using System.Collections.Concurrent;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.SharedKernel.Primitives;
using Microsoft.EntityFrameworkCore;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Dispatches the domain events of the aggregates a context tracks to their <see cref="IDomainEventHandler{TEvent}"/>s,
/// before saving, so the handlers' changes join the same transaction.
/// </summary>
internal static class DomainEventDispatcher
{
    // Handlers may change aggregates that raise more events; a cycle is a bug, so the rounds are bounded.
    private const int MaxRounds = 10;

    private static readonly ConcurrentDictionary<Type, EventInvoker> s_invokers = new();

    public static async Task DispatchAsync(DbContext db, IServiceProvider services, CancellationToken cancellationToken)
    {
        for (int round = 0; round < MaxRounds; round++)
        {
            List<IAggregateRoot> aggregates = [.. db.ChangeTracker.Entries<IAggregateRoot>()
                .Select(entry => entry.Entity)
                .Where(aggregate => aggregate.DomainEvents.Count > 0)];
            if (aggregates.Count == 0)
            {
                return;
            }

            List<IDomainEvent> events = [.. aggregates.SelectMany(aggregate => aggregate.DomainEvents)];
            aggregates.ForEach(aggregate => aggregate.ClearDomainEvents());
            foreach (IDomainEvent domainEvent in events)
            {
                EventInvoker invoker = s_invokers.GetOrAdd(
                    domainEvent.GetType(),
                    static type => (EventInvoker)Activator.CreateInstance(typeof(EventInvoker<>).MakeGenericType(type))!);
                await invoker.InvokeAsync(services, domainEvent, cancellationToken).ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException($"Domain event handlers kept raising events after {MaxRounds} rounds.");
    }

    private abstract class EventInvoker
    {
        public abstract Task InvokeAsync(IServiceProvider services, IDomainEvent domainEvent, CancellationToken cancellationToken);
    }

    private sealed class EventInvoker<TEvent> : EventInvoker
        where TEvent : IDomainEvent
    {
        public override async Task InvokeAsync(IServiceProvider services, IDomainEvent domainEvent, CancellationToken cancellationToken)
        {
            foreach (IDomainEventHandler<TEvent> handler in services.GetServices<IDomainEventHandler<TEvent>>())
            {
                await handler.HandleAsync((TEvent)domainEvent, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
