namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CancelOrder;

/// <summary>
/// The cancelled order.
/// </summary>
/// <param name="OrderId">The identifier.</param>
public sealed record CancelOrderResult(Guid OrderId);
