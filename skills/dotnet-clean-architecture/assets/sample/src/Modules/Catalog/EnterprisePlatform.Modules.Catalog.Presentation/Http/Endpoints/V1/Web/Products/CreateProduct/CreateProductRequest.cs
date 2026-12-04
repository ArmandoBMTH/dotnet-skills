namespace EnterprisePlatform.Modules.Catalog.Presentation.Http.Endpoints.V1.Web.Products.CreateProduct;

/// <summary>
/// The body of <c>POST /api/v1/web/products</c>.
/// </summary>
/// <param name="Sku">The stock-keeping unit.</param>
/// <param name="Name">The name.</param>
/// <param name="Price">The list price.</param>
internal sealed record CreateProductRequest(string Sku, string Name, decimal Price);
