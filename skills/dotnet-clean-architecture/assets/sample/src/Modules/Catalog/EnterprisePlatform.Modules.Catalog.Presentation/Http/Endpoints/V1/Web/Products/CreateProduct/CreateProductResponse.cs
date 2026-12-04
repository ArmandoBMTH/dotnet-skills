namespace EnterprisePlatform.Modules.Catalog.Presentation.Http.Endpoints.V1.Web.Products.CreateProduct;

/// <summary>
/// The answer of <c>POST /api/v1/web/products</c>.
/// </summary>
/// <param name="Id">The new product's identifier.</param>
internal sealed record CreateProductResponse(Guid Id);
