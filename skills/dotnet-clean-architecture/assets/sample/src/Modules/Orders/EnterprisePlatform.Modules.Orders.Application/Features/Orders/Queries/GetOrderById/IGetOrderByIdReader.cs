namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;

/// <summary>
/// Projects an order for reading, implemented by the infrastructure.
/// </summary>
public interface IGetOrderByIdReader
{
    /// <summary>
    /// Reads the order.
    /// </summary>
    /// <param name="orderId">The order.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The projection, or <see langword="null"/>.</returns>
    Task<GetOrderByIdResult?> ReadAsync(Guid orderId, CancellationToken cancellationToken = default);
}
