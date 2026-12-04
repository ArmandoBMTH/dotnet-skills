using EnterprisePlatform.Modules.Orders.Domain.Orders;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;

/// <summary>
/// Answers the query for the order's customer only.
/// </summary>
/// <param name="reader">The reader.</param>
/// <param name="currentUser">The customer.</param>
internal sealed class GetOrderByIdHandler(IGetOrderByIdReader reader, ICurrentUser currentUser) : IQueryHandler<GetOrderByIdQuery, GetOrderByIdResult>
{
    /// <inheritdoc />
    public async Task<Result<GetOrderByIdResult>> HandleAsync(GetOrderByIdQuery query, CancellationToken cancellationToken = default) =>
        await reader.ReadAsync(query.OrderId, cancellationToken) is { } order && order.CustomerId == currentUser.Id
            ? order
            : OrderErrors.NotFound;
}
