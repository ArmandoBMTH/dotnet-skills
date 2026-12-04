namespace EnterprisePlatform.Modules.Orders.Domain.Orders.Events;

/// <summary>
/// An order was placed. It carries what its handlers need, so they do not load the order again.
/// </summary>
/// <param name="OccurredAt">When it was placed.</param>
/// <param name="OrderId">The order.</param>
/// <param name="Lines">The products and quantities.</param>
public sealed record OrderCreatedDomainEvent(DateTimeOffset OccurredAt, OrderId OrderId, IReadOnlyList<(Guid ProductId, int Quantity)> Lines)
    : DomainEvent(OccurredAt);
