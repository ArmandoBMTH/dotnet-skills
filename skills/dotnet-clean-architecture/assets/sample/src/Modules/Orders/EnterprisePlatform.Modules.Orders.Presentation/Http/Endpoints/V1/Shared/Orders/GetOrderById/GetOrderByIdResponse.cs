namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Shared.Orders.GetOrderById;

/// <summary>
/// The answer of <c>GET /api/v1/orders/{id}</c>.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Status">The status.</param>
/// <param name="CreatedAt">When it was placed.</param>
/// <param name="Total">The order total.</param>
/// <param name="Lines">The lines.</param>
internal sealed record GetOrderByIdResponse(Guid Id, string Status, DateTimeOffset CreatedAt, decimal Total, IReadOnlyList<GetOrderByIdResponseLine> Lines);

/// <summary>
/// A line of <see cref="GetOrderByIdResponse"/>.
/// </summary>
/// <param name="ProductId">The product.</param>
/// <param name="ProductName">The product name when ordered.</param>
/// <param name="UnitPrice">The unit price when ordered.</param>
/// <param name="Quantity">The units.</param>
internal sealed record GetOrderByIdResponseLine(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);
