using EnterprisePlatform.Modules.Orders.Application.Permissions;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CancelOrder;

/// <summary>
/// Cancels a pending order of the current customer.
/// </summary>
/// <param name="OrderId">The order.</param>
public sealed record CancelOrderCommand(Guid OrderId) : ICommand<CancelOrderResult>, ISecuredRequest
{
    /// <inheritdoc />
    public string RequiredPermission => OrdersPermissions.Write;
}
