using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.Modules.Orders.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Events;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.DomainEventHandlers;

/// <summary>
/// Translates the domain event into the public integration event, stored in the outbox in the same transaction as the
/// order. The domain event stays inside the module; other modules see only the contract.
/// </summary>
/// <param name="unitOfWork">The orders unit of work.</param>
internal sealed class PublishOrderCreated(IOrdersUnitOfWork unitOfWork) : IDomainEventHandler<OrderCreatedDomainEvent>
{
    /// <inheritdoc />
    public Task HandleAsync(OrderCreatedDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        unitOfWork.AddIntegrationEvent(new OrderCreatedIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredAt,
            domainEvent.OrderId.Value,
            [.. domainEvent.Lines.Select(line => new OrderCreatedLine(line.ProductId, line.Quantity))]));
        return Task.CompletedTask;
    }
}
