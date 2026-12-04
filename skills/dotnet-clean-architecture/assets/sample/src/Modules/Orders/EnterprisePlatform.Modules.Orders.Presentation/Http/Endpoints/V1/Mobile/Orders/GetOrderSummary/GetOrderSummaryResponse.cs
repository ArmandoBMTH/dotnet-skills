namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Mobile.Orders.GetOrderSummary;

/// <summary>
/// The answer of <c>GET /api/v1/mobile/orders/{id}/summary</c>: what the order list of the app shows, without lines.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Status">The status.</param>
/// <param name="Total">The order total.</param>
internal sealed record GetOrderSummaryResponse(Guid Id, string Status, decimal Total);
