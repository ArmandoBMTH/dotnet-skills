namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Web.Orders.CreateOrder;

/// <summary>
/// The answer of <c>POST /api/v1/web/orders</c>.
/// </summary>
/// <param name="Id">The new order's identifier.</param>
/// <param name="Total">The order total.</param>
internal sealed record CreateOrderResponse(Guid Id, decimal Total);
