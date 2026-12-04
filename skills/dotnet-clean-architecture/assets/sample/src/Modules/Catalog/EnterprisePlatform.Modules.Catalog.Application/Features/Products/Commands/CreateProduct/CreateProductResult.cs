namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Commands.CreateProduct;

/// <summary>
/// The created product.
/// </summary>
/// <param name="ProductId">The identifier.</param>
public sealed record CreateProductResult(Guid ProductId);
