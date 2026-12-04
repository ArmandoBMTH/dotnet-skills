namespace EnterprisePlatform.Modules.Catalog.Presentation.Http.Endpoints.V1.Shared.Products.GetProductById;

/// <summary>
/// The answer of <c>GET /api/v1/products/{id}</c>.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Sku">The stock-keeping unit.</param>
/// <param name="Name">The name.</param>
/// <param name="Price">The list price.</param>
/// <param name="UnitsSold">The units sold so far.</param>
internal sealed record GetProductByIdResponse(Guid Id, string Sku, string Name, decimal Price, int UnitsSold);
