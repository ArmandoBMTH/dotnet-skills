using EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;

namespace EnterprisePlatform.Modules.Catalog.Presentation.Http.Endpoints.V1.Shared.Products.GetProductById;

/// <summary>
/// Reads a product, for every client.
/// </summary>
internal sealed class GetProductByIdEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Shared, "products", "Catalog")
            .MapGet("/{id}", HandleAsync)
            .WithName("GetProductByIdV1");

    private static async Task<Results<Ok<GetProductByIdResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        Guid id,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        Result<GetProductByIdResult> result = await dispatcher.QueryAsync(new GetProductByIdQuery(id), cancellationToken);
        return result
            .Map(product => new GetProductByIdResponse(product.ProductId, product.Sku, product.Name, product.Price, product.UnitsSold))
            .ToHttpResult();
    }
}
