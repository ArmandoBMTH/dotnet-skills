namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;

/// <summary>
/// An order as the read side projects it.
/// </summary>
/// <param name="OrderId">The identifier.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="Status">The status name.</param>
/// <param name="CreatedAt">When it was placed.</param>
/// <param name="Total">The order total.</param>
/// <param name="Lines">The lines.</param>
public sealed record GetOrderByIdResult(Guid OrderId, string CustomerId, string Status, DateTimeOffset CreatedAt, decimal Total, IReadOnlyList<GetOrderByIdLine> Lines);

/// <summary>
/// A line of <see cref="GetOrderByIdResult"/>.
/// </summary>
/// <param name="ProductId">The product.</param>
/// <param name="ProductName">The product name when ordered.</param>
/// <param name="UnitPrice">The unit price when ordered.</param>
/// <param name="Quantity">The units.</param>
public sealed record GetOrderByIdLine(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);
