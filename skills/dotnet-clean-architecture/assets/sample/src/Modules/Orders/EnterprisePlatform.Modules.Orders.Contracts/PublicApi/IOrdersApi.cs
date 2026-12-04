using EnterprisePlatform.Modules.Orders.Contracts.PublicApi.Models;
using EnterprisePlatform.SharedKernel.Results;

namespace EnterprisePlatform.Modules.Orders.Contracts.PublicApi;

/// <summary>
/// The synchronous, in-process API the orders module offers to other modules.
/// </summary>
public interface IOrdersApi
{
    /// <summary>
    /// Reads the summary of an order.
    /// </summary>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The summary, or a not-found error.</returns>
    Task<Result<OrderSummary>> GetOrderSummaryAsync(Guid orderId, CancellationToken cancellationToken = default);
}
