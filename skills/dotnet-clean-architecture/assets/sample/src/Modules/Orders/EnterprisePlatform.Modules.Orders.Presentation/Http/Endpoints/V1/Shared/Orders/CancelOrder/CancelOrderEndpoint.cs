using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CancelOrder;

namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Shared.Orders.CancelOrder;

/// <summary>
/// Cancels a pending order of the caller: <c>POST /api/v1/orders/{id}/cancellation</c>, 204 on success.
/// </summary>
internal sealed class CancelOrderEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Shared, "orders", "Orders")
            .MapPost("/{id}/cancellation", HandleAsync)
            .WithName("CancelOrderV1");

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> HandleAsync(
        Guid id,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        Result<CancelOrderResult> result = await dispatcher.SendAsync(new CancelOrderCommand(id), cancellationToken);
        return result.ToResult().ToHttpResult();
    }
}
