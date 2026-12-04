using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

namespace EnterprisePlatform.Modules.Orders.Contracts.IntegrationEvents.V1;

/// <summary>
/// An order was cancelled. Version 1.
/// </summary>
/// <param name="Id">The occurrence identifier (consumers' inbox key).</param>
/// <param name="OccurredAt">When the order was cancelled.</param>
/// <param name="OrderId">The order.</param>
public sealed record OrderCancelledIntegrationEvent(Guid Id, DateTimeOffset OccurredAt, Guid OrderId) : IIntegrationEvent;
