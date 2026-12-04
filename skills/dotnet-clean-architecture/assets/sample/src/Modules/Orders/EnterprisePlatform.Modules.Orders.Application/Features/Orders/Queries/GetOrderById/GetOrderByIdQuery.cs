using EnterprisePlatform.Modules.Orders.Application.Permissions;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;

/// <summary>
/// Reads an order of the current customer.
/// </summary>
/// <param name="OrderId">The order.</param>
public sealed record GetOrderByIdQuery(Guid OrderId) : IQuery<GetOrderByIdResult>, ISecuredRequest
{
    /// <inheritdoc />
    public string RequiredPermission => OrdersPermissions.Read;
}
