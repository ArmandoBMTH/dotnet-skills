namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Web.Orders.CreateOrder;

/// <summary>
/// The body of <c>POST /api/v1/web/orders</c>.
/// </summary>
/// <param name="ShippingAddress">The delivery address.</param>
/// <param name="Lines">The products and quantities.</param>
internal sealed record CreateOrderRequest(CreateOrderRequestAddress ShippingAddress, IReadOnlyList<CreateOrderRequestLine> Lines);

/// <summary>
/// The delivery address of <see cref="CreateOrderRequest"/>.
/// </summary>
/// <param name="Street">The street and number.</param>
/// <param name="City">The city.</param>
/// <param name="PostalCode">The postal code.</param>
/// <param name="CountryCode">The ISO 3166-1 alpha-2 country code.</param>
internal sealed record CreateOrderRequestAddress(string Street, string City, string PostalCode, string CountryCode);

/// <summary>
/// A line of <see cref="CreateOrderRequest"/>.
/// </summary>
/// <param name="ProductId">The catalog product.</param>
/// <param name="Quantity">The units.</param>
internal sealed record CreateOrderRequestLine(Guid ProductId, int Quantity);
