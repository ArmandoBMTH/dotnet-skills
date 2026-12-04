using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;
using EnterprisePlatform.Modules.Orders.Contracts.PublicApi;
using EnterprisePlatform.Modules.Orders.Contracts.PublicApi.Models;
using EnterprisePlatform.Modules.Orders.Domain.Orders;

namespace EnterprisePlatform.Modules.Orders.Application.PublicApi;

/// <summary>
/// The orders module's public API, read through the reader (module-to-module calls skip user permissions).
/// </summary>
/// <param name="reader">The order reader.</param>
internal sealed class OrdersApi(IGetOrderByIdReader reader) : IOrdersApi
{
    /// <inheritdoc />
    public async Task<Result<OrderSummary>> GetOrderSummaryAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        await reader.ReadAsync(orderId, cancellationToken) is { } order
            ? new OrderSummary(order.OrderId, order.Status, order.Total)
            : OrderErrors.NotFound;
}
