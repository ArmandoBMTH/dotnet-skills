namespace EnterprisePlatform.Modules.Catalog.Contracts.PublicApi.Models;

/// <summary>
/// What other modules may know about a product: never the catalog's aggregate.
/// </summary>
/// <param name="ProductId">The identifier.</param>
/// <param name="Sku">The stock-keeping unit.</param>
/// <param name="Name">The name.</param>
/// <param name="Price">The current list price.</param>
public sealed record ProductSummary(Guid ProductId, string Sku, string Name, decimal Price);
