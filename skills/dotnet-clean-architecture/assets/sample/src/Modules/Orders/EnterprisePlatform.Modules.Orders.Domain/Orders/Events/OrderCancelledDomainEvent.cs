namespace EnterprisePlatform.Modules.Orders.Domain.Orders.Events;

/// <summary>
/// An order was cancelled.
/// </summary>
/// <param name="OccurredAt">When it was cancelled.</param>
/// <param name="OrderId">The order.</param>
public sealed record OrderCancelledDomainEvent(DateTimeOffset OccurredAt, OrderId OrderId) : DomainEvent(OccurredAt);
