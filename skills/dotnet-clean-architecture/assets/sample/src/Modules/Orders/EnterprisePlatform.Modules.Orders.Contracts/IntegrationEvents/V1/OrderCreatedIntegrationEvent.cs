using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

namespace EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;

/// <summary>
/// An order was placed. Version 1: add optional members only; a breaking change is a new type in <c>V2</c>.
/// </summary>
/// <param name="Id">The occurrence identifier (consumers' inbox key).</param>
/// <param name="OccurredAt">When the order was placed.</param>
/// <param name="OrderId">The order.</param>
/// <param name="Lines">The products and quantities.</param>
public sealed record OrderCreatedIntegrationEvent(Guid Id, DateTimeOffset OccurredAt, Guid OrderId, IReadOnlyList<OrderCreatedLine> Lines)
    : IIntegrationEvent;
