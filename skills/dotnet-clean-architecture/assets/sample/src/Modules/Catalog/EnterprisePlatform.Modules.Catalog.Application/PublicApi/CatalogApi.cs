using EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;
using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi;
using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi.Models;
using EnterprisePlatform.Modules.Catalog.Domain.Products;

namespace EnterprisePlatform.Modules.Catalog.Application.PublicApi;

/// <summary>
/// The catalog's public API. Module-to-module calls read through the reader, not the dispatcher: the calling module's
/// use case already authorized its user, who need not hold catalog permissions.
/// </summary>
/// <param name="reader">The product reader.</param>
internal sealed class CatalogApi(IGetProductByIdReader reader) : ICatalogApi
{
    /// <inheritdoc />
    public async Task<Result<ProductSummary>> GetProductSummaryAsync(Guid productId, CancellationToken cancellationToken = default) =>
        await reader.ReadAsync(productId, cancellationToken) is { } product
            ? new ProductSummary(product.ProductId, product.Sku, product.Name, product.Price)
            : ProductErrors.NotFound;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductSummary>> GetProductSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(productIds.Count, MaxBatch);
        IReadOnlyList<GetProductByIdResult> products = await reader.ReadManyAsync(productIds, cancellationToken);
        return [.. products.Select(product => new ProductSummary(product.ProductId, product.Sku, product.Name, product.Price))];
    }

    private const int MaxBatch = 100;
}
