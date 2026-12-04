using EnterprisePlatform.Modules.Catalog.Application.Features.Products.Commands.CreateProduct;

namespace EnterprisePlatform.Modules.Catalog.Presentation.Http.Endpoints.V1.Web.Products.CreateProduct;

/// <summary>
/// Back-office creation of a product, for the web client only.
/// </summary>
internal sealed class CreateProductEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Web, "products", "Catalog")
            .MapPost("/", HandleAsync)
            .WithName("CreateProductV1Web");

    // HTTP in, command out, result to HTTP: no business rule here.
    private static async Task<Results<Created<CreateProductResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        CreateProductRequest request,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        Result<CreateProductResult> result = await dispatcher.SendAsync(new CreateProductCommand(request.Sku, request.Name, request.Price), cancellationToken);
        return result
            .Map(created => new CreateProductResponse(created.ProductId))
            .ToCreatedHttpResult(created => $"/api/v1/products/{created.Id}");
    }
}
