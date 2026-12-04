using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi.Models;
using EnterprisePlatform.SharedKernel.Results;

namespace EnterprisePlatform.Modules.Catalog.Contracts.PublicApi;

/// <summary>
/// The synchronous, in-process API the catalog offers to other modules.
/// </summary>
public interface ICatalogApi
{
    /// <summary>
    /// Reads the summary of a product, with its current list price.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The summary, or a not-found error.</returns>
    Task<Result<ProductSummary>> GetProductSummaryAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the summaries of several products in one call (one query), for use cases that handle many at once.
    /// </summary>
    /// <param name="productIds">The product identifiers, at most 100.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The summaries of the products that exist; unknown identifiers are absent.</returns>
    Task<IReadOnlyList<ProductSummary>> GetProductSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default);
}
