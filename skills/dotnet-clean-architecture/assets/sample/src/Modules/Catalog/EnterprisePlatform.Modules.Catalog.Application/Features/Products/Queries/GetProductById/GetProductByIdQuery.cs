using EnterprisePlatform.Modules.Catalog.Application.Permissions;

namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;

/// <summary>
/// Reads one product.
/// </summary>
/// <param name="ProductId">The identifier.</param>
public sealed record GetProductByIdQuery(Guid ProductId) : IQuery<GetProductByIdResult>, ISecuredRequest
{
    /// <inheritdoc />
    public string RequiredPermission => CatalogPermissions.Read;
}
