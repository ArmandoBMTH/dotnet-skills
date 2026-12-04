namespace EnterprisePlatform.Modules.Catalog.Domain.Products;

/// <summary>
/// The expected failures of the product aggregate, with stable codes.
/// </summary>
public static class ProductErrors
{
    /// <summary>
    /// The SKU format is invalid.
    /// </summary>
    public static readonly Error InvalidSku = Error.Validation("Product.InvalidSku", "The SKU must be 3 to 32 letters, digits or dashes.", "sku");

    /// <summary>
    /// The name is empty or too long.
    /// </summary>
    public static readonly Error InvalidName = Error.Validation("Product.InvalidName", $"The name must have 1 to {Product.NameMaxLength} characters.", "name");

    /// <summary>
    /// The price is not positive.
    /// </summary>
    public static readonly Error InvalidPrice = Error.Validation("Product.InvalidPrice", "The price must be greater than zero.", "price");

    /// <summary>
    /// No product has the identifier.
    /// </summary>
    public static readonly Error NotFound = Error.NotFound("Product.NotFound", "The product does not exist.");

    /// <summary>
    /// Another product has the SKU.
    /// </summary>
    public static readonly Error DuplicateSku = Error.Conflict("Product.DuplicateSku", "Another product has this SKU.");
}
