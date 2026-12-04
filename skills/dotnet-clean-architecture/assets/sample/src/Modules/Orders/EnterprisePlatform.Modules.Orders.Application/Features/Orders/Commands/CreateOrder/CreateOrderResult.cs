namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CreateOrder;

/// <summary>
/// The placed order.
/// </summary>
/// <param name="OrderId">The identifier.</param>
/// <param name="Total">The total at the catalog's current prices.</param>
public sealed record CreateOrderResult(Guid OrderId, decimal Total);
