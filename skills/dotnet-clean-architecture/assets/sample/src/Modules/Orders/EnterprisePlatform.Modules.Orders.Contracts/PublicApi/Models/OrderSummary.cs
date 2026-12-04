namespace EnterprisePlatform.Modules.Orders.Contracts.PublicApi.Models;

/// <summary>
/// What other modules may know about an order.
/// </summary>
/// <param name="OrderId">The identifier.</param>
/// <param name="Status">The status name: Pending, Confirmed or Cancelled.</param>
/// <param name="Total">The order total.</param>
public sealed record OrderSummary(Guid OrderId, string Status, decimal Total);
