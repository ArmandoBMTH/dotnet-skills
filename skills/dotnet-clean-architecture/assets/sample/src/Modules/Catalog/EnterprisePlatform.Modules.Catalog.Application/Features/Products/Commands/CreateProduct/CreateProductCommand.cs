using EnterprisePlatform.Modules.Catalog.Application.Permissions;

namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Commands.CreateProduct;

/// <summary>
/// Adds a product to the catalog.
/// </summary>
/// <param name="Sku">The stock-keeping unit.</param>
/// <param name="Name">The name.</param>
/// <param name="Price">The list price.</param>
public sealed record CreateProductCommand(string Sku, string Name, decimal Price) : ICommand<CreateProductResult>, ISecuredRequest
{
    /// <inheritdoc />
    public string RequiredPermission => CatalogPermissions.Write;
}
