using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CreateOrder;

namespace EnterprisePlatform.Modules.Orders.Presentation.Http.Endpoints.V1.Web.Orders.CreateOrder;

/// <summary>
/// Places an order from the web checkout.
/// </summary>
internal sealed class CreateOrderEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Web, "orders", "Orders")
            .MapPost("/", HandleAsync)
            .WithName("CreateOrderV1Web");

    private static async Task<Results<Created<CreateOrderResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        CreateOrderRequest request,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        CreateOrderCommand command = new(
            request.ShippingAddress.Street,
            request.ShippingAddress.City,
            request.ShippingAddress.PostalCode,
            request.ShippingAddress.CountryCode,
            [.. request.Lines.Select(line => new CreateOrderLine(line.ProductId, line.Quantity))]);
        Result<CreateOrderResult> result = await dispatcher.SendAsync(command, cancellationToken);
        return result
            .Map(created => new CreateOrderResponse(created.OrderId, created.Total))
            .ToCreatedHttpResult(created => $"/api/v1/orders/{created.Id}");
    }
}
