using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;
using EnterprisePlatform.Modules.Orders.Domain.Orders;

namespace EnterprisePlatform.Modules.Orders.Infrastructure.Persistence.ReadModels.Orders;

/// <summary>
/// Projects an order and its lines without tracking.
/// </summary>
/// <param name="db">The orders context.</param>
internal sealed class GetOrderByIdReader(OrdersDbContext db) : IGetOrderByIdReader
{
    /// <inheritdoc />
    public async Task<GetOrderByIdResult?> ReadAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        OrderId id = new(orderId);
        Order? order = await db.Set<Order>()
            .AsNoTracking()
            .Include(item => item.Items)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return order is null
            ? null
            : new GetOrderByIdResult(
                order.Id.Value,
                order.CustomerId,
                order.Status.Name,
                order.CreatedAt,
                order.Total,
                [.. order.Items.Select(item => new GetOrderByIdLine(item.ProductId, item.ProductName, item.UnitPrice, item.Quantity))]);
    }
}
