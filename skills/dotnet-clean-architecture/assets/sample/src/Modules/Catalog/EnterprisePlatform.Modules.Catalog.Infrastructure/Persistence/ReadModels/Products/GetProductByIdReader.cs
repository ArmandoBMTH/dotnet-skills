using EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;
using EnterprisePlatform.Modules.Catalog.Domain.Products;

namespace EnterprisePlatform.Modules.Catalog.Infrastructure.Persistence.ReadModels.Products;

/// <summary>
/// Projects a product straight from the table, without tracking or loading the aggregate.
/// </summary>
/// <param name="db">The catalog context.</param>
internal sealed class GetProductByIdReader(CatalogDbContext db) : IGetProductByIdReader
{
    /// <inheritdoc />
    public Task<GetProductByIdResult?> ReadAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        ProductId id = new(productId);
        return db.Set<Product>()
            .AsNoTracking()
            .Where(product => product.Id == id)
            .Select(product => new GetProductByIdResult(product.Id.Value, product.Sku.Value, product.Name, product.Price, product.UnitsSold))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GetProductByIdResult>> ReadManyAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
    {
        List<ProductId> ids = [.. productIds.Select(id => new ProductId(id))];
        return await db.Set<Product>()
            .AsNoTracking()
            .Where(product => ids.Contains(product.Id))
            .Select(product => new GetProductByIdResult(product.Id.Value, product.Sku.Value, product.Name, product.Price, product.UnitsSold))
            .ToListAsync(cancellationToken);
    }
}
