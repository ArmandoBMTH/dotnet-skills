using System.Collections.Concurrent;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.InMemory;

/// <summary>
/// Delivers integration events to every <see cref="IEventHandler{TEvent}"/> in the process, each in its own scope, so one
/// module's failure neither stops nor shares state with the others. The outbox processors call it after the publishing
/// transaction committed. When a handler fails, the others still run and the failure is rethrown: the outbox retries the
/// message, and the inboxes skip the handlers that already succeeded.
/// </summary>
/// <param name="scopeFactory">Creates the scope of each handler.</param>
public sealed class InMemoryEventBus(IServiceScopeFactory scopeFactory) : IEventBus
{
    private static readonly ConcurrentDictionary<Type, EventInvoker> s_invokers = new();

    /// <inheritdoc />
    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        EventInvoker invoker = s_invokers.GetOrAdd(
            integrationEvent.GetType(),
            static type => (EventInvoker)Activator.CreateInstance(typeof(EventInvoker<>).MakeGenericType(type))!);
        return invoker.InvokeAsync(scopeFactory, integrationEvent, cancellationToken);
    }

    private abstract class EventInvoker
    {
        public abstract Task InvokeAsync(IServiceScopeFactory scopeFactory, IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
    }

    private sealed class EventInvoker<TEvent> : EventInvoker
        where TEvent : IIntegrationEvent
    {
        public override async Task InvokeAsync(IServiceScopeFactory scopeFactory, IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            int count;
            AsyncServiceScope counting = scopeFactory.CreateAsyncScope();
            await using (counting.ConfigureAwait(false))
            {
                count = counting.ServiceProvider.GetServices<IEventHandler<TEvent>>().Count();
            }

            List<Exception>? failures = null;
            for (int index = 0; index < count; index++)
            {
                AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    try
                    {
                        IEventHandler<TEvent> handler = scope.ServiceProvider.GetServices<IEventHandler<TEvent>>().ElementAt(index);
                        await handler.HandleAsync((TEvent)integrationEvent, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        (failures ??= []).Add(exception);
                    }
                }
            }

            if (failures is not null)
            {
                throw new AggregateException($"{failures.Count} handler(s) of {typeof(TEvent).Name} failed.", failures);
            }
        }
    }
}
