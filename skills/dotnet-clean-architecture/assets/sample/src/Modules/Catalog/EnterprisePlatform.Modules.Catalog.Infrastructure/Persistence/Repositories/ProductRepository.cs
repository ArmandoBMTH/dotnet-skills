using EnterprisePlatform.Modules.Catalog.Domain.Products;
using EnterprisePlatform.Modules.Catalog.Domain.Products.Repositories;
using EnterprisePlatform.Modules.Catalog.Domain.Products.ValueObjects;

namespace EnterprisePlatform.Modules.Catalog.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of the product repository.
/// </summary>
/// <param name="db">The catalog context.</param>
internal sealed class ProductRepository(CatalogDbContext db) : IProductRepository
{
    /// <inheritdoc />
    public Task<Product?> FindAsync(ProductId id, CancellationToken cancellationToken = default) =>
        db.Set<Product>().FirstOrDefaultAsync(product => product.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<bool> SkuExistsAsync(Sku sku, CancellationToken cancellationToken = default) =>
        db.Set<Product>().AnyAsync(product => product.Sku == sku, cancellationToken);

    /// <inheritdoc />
    public void Add(Product product) => db.Set<Product>().Add(product);
}
