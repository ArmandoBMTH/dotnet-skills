namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;

/// <summary>
/// Projects a product for reading, implemented by the infrastructure without loading the aggregate.
/// </summary>
public interface IGetProductByIdReader
{
    /// <summary>
    /// Reads the product.
    /// </summary>
    /// <param name="productId">The identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The projection, or <see langword="null"/>.</returns>
    Task<GetProductByIdResult?> ReadAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads several products in one query.
    /// </summary>
    /// <param name="productIds">The identifiers.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The projections of the products that exist.</returns>
    Task<IReadOnlyList<GetProductByIdResult>> ReadManyAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default);
}
