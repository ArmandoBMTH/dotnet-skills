using Microsoft.Extensions.Logging;
using MyApp.Sales.Domain;

namespace MyApp.Sales.Application;

/// <summary>
/// Submits draft orders.
/// </summary>
/// <param name="repository">The order repository.</param>
/// <param name="unitOfWork">Saves the changes.</param>
/// <param name="timeProvider">The clock used to stamp the operation.</param>
/// <param name="logger">The logger for this handler.</param>
public sealed partial class PlaceOrderHandler(
    IOrderRepository repository,
    ISalesUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<PlaceOrderHandler> logger)
{
    /// <summary>
    /// Submits the order with the given identifier.
    /// </summary>
    /// <param name="orderId">The identifier of the order.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The read model of the order, or <see langword="null"/> if it does not exist or cannot be placed.</returns>
    public async Task<OrderDto?> HandleAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        Order? order = await repository.FindAsync(orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        if (!order.TryPlace())
        {
            LogOrderNotPlaced(logger, orderId, order.Status);
            return null;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        DateTimeOffset placedAt = timeProvider.GetUtcNow();
        LogOrderPlaced(logger, orderId, placedAt);
        return order.ToDto();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} placed at {PlacedAt}.")]
    private static partial void LogOrderPlaced(ILogger logger, Guid orderId, DateTimeOffset placedAt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} could not be placed from status {Status}.")]
    private static partial void LogOrderNotPlaced(ILogger logger, Guid orderId, OrderStatus status);
}
