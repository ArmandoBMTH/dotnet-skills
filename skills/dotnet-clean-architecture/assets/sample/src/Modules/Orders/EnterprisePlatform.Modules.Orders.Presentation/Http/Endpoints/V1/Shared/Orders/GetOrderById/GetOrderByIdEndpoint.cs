using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;

namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Shared.Orders.GetOrderById;

/// <summary>
/// Reads an order of the caller, for every client.
/// </summary>
internal sealed class GetOrderByIdEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Shared, "orders", "Orders")
            .MapGet("/{id}", HandleAsync)
            .WithName("GetOrderByIdV1");

    private static async Task<Results<Ok<GetOrderByIdResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        Guid id,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        Result<GetOrderByIdResult> result = await dispatcher.QueryAsync(new GetOrderByIdQuery(id), cancellationToken);
        return result
            .Map(order => new GetOrderByIdResponse(
                order.OrderId,
                order.Status,
                order.CreatedAt,
                order.Total,
                [.. order.Lines.Select(line => new GetOrderByIdResponseLine(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity))]))
            .ToHttpResult();
    }
}
