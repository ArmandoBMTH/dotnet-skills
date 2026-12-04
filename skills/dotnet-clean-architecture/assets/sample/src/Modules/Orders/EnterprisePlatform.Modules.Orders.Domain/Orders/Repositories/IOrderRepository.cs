namespace EnterprisePlatform.Modules.Orders.Domain.Orders.Repositories;

/// <summary>
/// Loads and adds order aggregates, with their lines. Saving is the unit of work's job.
/// </summary>
public interface IOrderRepository
{
    /// <summary>
    /// Finds an order of a customer to change it.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="customerId">The customer; an order of another customer is not found.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The order, or <see langword="null"/>.</returns>
    Task<Order?> FindAsync(OrderId id, string customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new order.
    /// </summary>
    /// <param name="order">The order.</param>
    void Add(Order order);
}
