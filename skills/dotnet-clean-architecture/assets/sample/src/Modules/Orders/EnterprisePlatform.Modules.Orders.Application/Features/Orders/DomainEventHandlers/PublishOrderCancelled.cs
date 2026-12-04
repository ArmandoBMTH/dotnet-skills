using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.Modules.Orders.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Events;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.DomainEventHandlers;

/// <summary>
/// Publishes the cancellation to other modules through the outbox.
/// </summary>
/// <param name="unitOfWork">The orders unit of work.</param>
internal sealed class PublishOrderCancelled(IOrdersUnitOfWork unitOfWork) : IDomainEventHandler<OrderCancelledDomainEvent>
{
    /// <inheritdoc />
    public Task HandleAsync(OrderCancelledDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        unitOfWork.AddIntegrationEvent(new OrderCancelledIntegrationEvent(domainEvent.Id, domainEvent.OccurredAt, domainEvent.OrderId.Value));
        return Task.CompletedTask;
    }
}
