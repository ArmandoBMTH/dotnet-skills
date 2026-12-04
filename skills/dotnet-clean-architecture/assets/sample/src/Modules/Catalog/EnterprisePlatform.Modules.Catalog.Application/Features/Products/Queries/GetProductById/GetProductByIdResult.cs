namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;

/// <summary>
/// A product as the read side projects it.
/// </summary>
/// <param name="ProductId">The identifier.</param>
/// <param name="Sku">The stock-keeping unit.</param>
/// <param name="Name">The name.</param>
/// <param name="Price">The list price.</param>
/// <param name="UnitsSold">The units sold so far.</param>
public sealed record GetProductByIdResult(Guid ProductId, string Sku, string Name, decimal Price, int UnitsSold);
