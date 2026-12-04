using EnterprisePlatform.Modules.Orders.Domain.Orders;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Repositories;

namespace EnterprisePlatform.Modules.Orders.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of the order repository; loads the whole aggregate.
/// </summary>
/// <param name="db">The orders context.</param>
internal sealed class OrderRepository(OrdersDbContext db) : IOrderRepository
{
    /// <inheritdoc />
    public Task<Order?> FindAsync(OrderId id, string customerId, CancellationToken cancellationToken = default) =>
        db.Set<Order>()
            .Include(order => order.Items)
            .FirstOrDefaultAsync(order => order.Id == id && order.CustomerId == customerId, cancellationToken);

    /// <inheritdoc />
    public void Add(Order order) => db.Set<Order>().Add(order);
}
