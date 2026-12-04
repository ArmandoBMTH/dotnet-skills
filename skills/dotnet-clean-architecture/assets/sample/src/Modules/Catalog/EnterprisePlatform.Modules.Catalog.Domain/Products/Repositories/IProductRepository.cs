using EnterprisePlatform.Modules.Catalog.Domain.Products.ValueObjects;

namespace EnterprisePlatform.Modules.Catalog.Domain.Products.Repositories;

/// <summary>
/// Loads and adds product aggregates. Saving is the unit of work's job.
/// </summary>
public interface IProductRepository
{
    /// <summary>
    /// Finds a product to change it.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The product, or <see langword="null"/>.</returns>
    Task<Product?> FindAsync(ProductId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a SKU is taken.
    /// </summary>
    /// <param name="sku">The SKU.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when another product has it.</returns>
    Task<bool> SkuExistsAsync(Sku sku, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new product.
    /// </summary>
    /// <param name="product">The product.</param>
    void Add(Product product);
}
