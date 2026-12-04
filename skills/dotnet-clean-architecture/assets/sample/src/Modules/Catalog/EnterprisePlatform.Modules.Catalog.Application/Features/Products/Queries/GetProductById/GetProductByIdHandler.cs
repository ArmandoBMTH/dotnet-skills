using EnterprisePlatform.Modules.Catalog.Domain.Products;

namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;

/// <summary>
/// Answers the query from the reader.
/// </summary>
/// <param name="reader">The reader.</param>
internal sealed class GetProductByIdHandler(IGetProductByIdReader reader) : IQueryHandler<GetProductByIdQuery, GetProductByIdResult>
{
    /// <inheritdoc />
    public async Task<Result<GetProductByIdResult>> HandleAsync(GetProductByIdQuery query, CancellationToken cancellationToken = default) =>
        await reader.ReadAsync(query.ProductId, cancellationToken) is { } product ? product : ProductErrors.NotFound;
}
