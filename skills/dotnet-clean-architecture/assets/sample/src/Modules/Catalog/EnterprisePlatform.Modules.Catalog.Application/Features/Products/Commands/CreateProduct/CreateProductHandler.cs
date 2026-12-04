using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Catalog.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Catalog.Domain.Products;
using EnterprisePlatform.Modules.Catalog.Domain.Products.Repositories;

namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Commands.CreateProduct;

/// <summary>
/// Creates the product and saves it.
/// </summary>
/// <param name="products">The repository.</param>
/// <param name="unitOfWork">The catalog's unit of work.</param>
internal sealed class CreateProductHandler(IProductRepository products, ICatalogUnitOfWork unitOfWork)
    : ICommandHandler<CreateProductCommand, CreateProductResult>
{
    /// <inheritdoc />
    public async Task<Result<CreateProductResult>> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken = default)
    {
        Result<Product> created = Product.Create(command.Sku, command.Name, command.Price);
        if (created.IsFailure)
        {
            return Result<CreateProductResult>.Failure(created.Errors);
        }

        Product product = created.Value;

        // Friendly answer for the common case; under concurrency the unique index decides (Persistence.Duplicate).
        if (await products.SkuExistsAsync(product.Sku, cancellationToken))
        {
            return ProductErrors.DuplicateSku;
        }

        products.Add(product);
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error == PersistenceErrors.Duplicate ? ProductErrors.DuplicateSku : saved.Error;
        }

        return new CreateProductResult(product.Id.Value);
    }
}
