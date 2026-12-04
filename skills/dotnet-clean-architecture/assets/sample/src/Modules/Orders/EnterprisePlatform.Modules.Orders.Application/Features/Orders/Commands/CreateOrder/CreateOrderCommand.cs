using EnterprisePlatform.Modules.Orders.Application.Permissions;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CreateOrder;

/// <summary>
/// Places an order for the current customer.
/// </summary>
/// <param name="Street">The delivery street and number.</param>
/// <param name="City">The delivery city.</param>
/// <param name="PostalCode">The delivery postal code.</param>
/// <param name="CountryCode">The delivery country, ISO 3166-1 alpha-2.</param>
/// <param name="Lines">The products and quantities.</param>
public sealed record CreateOrderCommand(string Street, string City, string PostalCode, string CountryCode, IReadOnlyList<CreateOrderLine> Lines)
    : ICommand<CreateOrderResult>, ISecuredRequest
{
    /// <inheritdoc />
    public string RequiredPermission => OrdersPermissions.Write;
}

/// <summary>
/// A requested line.
/// </summary>
/// <param name="ProductId">The catalog product.</param>
/// <param name="Quantity">The units.</param>
public sealed record CreateOrderLine(Guid ProductId, int Quantity);
