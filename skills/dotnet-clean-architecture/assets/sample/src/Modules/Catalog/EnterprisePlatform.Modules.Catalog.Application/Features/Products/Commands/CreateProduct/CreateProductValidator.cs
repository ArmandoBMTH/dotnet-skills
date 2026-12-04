namespace EnterprisePlatform.Modules.Catalog.Application.Features.Products.Commands.CreateProduct;

/// <summary>
/// The shape of the request; the product aggregate keeps the business rules (format, ranges).
/// </summary>
internal sealed class CreateProductValidator : IValidator<CreateProductCommand>
{
    /// <inheritdoc />
    public Result Validate(CreateProductCommand instance) => ResultExtensions.Combine(
        Result.SuccessIf(!string.IsNullOrWhiteSpace(instance.Sku), Error.Validation("Product.SkuRequired", "The SKU is required.", "sku")),
        Result.SuccessIf(!string.IsNullOrWhiteSpace(instance.Name), Error.Validation("Product.NameRequired", "The name is required.", "name")));
}
