using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;

namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Mobile.Orders.GetOrderSummary;

/// <summary>
/// A compact order for the mobile apps: the same use case as the shared endpoint, a smaller response that can evolve with
/// the app without touching the web contract.
/// </summary>
internal sealed class GetOrderSummaryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Mobile, "orders", "Orders")
            .MapGet("/{id}/summary", HandleAsync)
            .WithName("GetOrderSummaryV1Mobile");

    private static async Task<Results<Ok<GetOrderSummaryResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        Guid id,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        Result<GetOrderByIdResult> result = await dispatcher.QueryAsync(new GetOrderByIdQuery(id), cancellationToken);
        return result.Map(order => new GetOrderSummaryResponse(order.OrderId, order.Status, order.Total)).ToHttpResult();
    }
}
