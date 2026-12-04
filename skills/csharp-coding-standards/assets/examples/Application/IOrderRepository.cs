using MyApp.Sales.Domain;

namespace MyApp.Sales.Application;

/// <summary>
/// Persists and retrieves <see cref="Order"/> aggregates.
/// </summary>
public interface IOrderRepository
{
    /// <summary>
    /// Finds an order by its identifier.
    /// </summary>
    /// <param name="id">The identifier of the order.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The order, or <see langword="null"/> if it does not exist.</returns>
    Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken = default);
}
