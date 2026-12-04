using EnterprisePlatform.Modules.Catalog.Domain.Products.ValueObjects;

namespace EnterprisePlatform.Modules.Catalog.Domain.Products;

/// <summary>
/// A product of the catalog. Its price is the list price other modules read through the catalog's public API.
/// </summary>
public sealed class Product : AggregateRoot<ProductId>
{
    /// <summary>
    /// The maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 200;

    private Product(ProductId id, Sku sku, string name, decimal price)
        : base(id)
    {
        Sku = sku;
        Name = name;
        Price = price;
    }

    // For EF Core.
    private Product()
    {
        Sku = null!;
        Name = null!;
    }

    /// <summary>
    /// Gets the stock-keeping unit, unique in the catalog.
    /// </summary>
    public Sku Sku { get; private set; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the list price, in the platform currency.
    /// </summary>
    public decimal Price { get; private set; }

    /// <summary>
    /// Gets the units sold, updated from the orders module's events.
    /// </summary>
    public int UnitsSold { get; private set; }

    /// <summary>
    /// Creates a product.
    /// </summary>
    /// <param name="sku">The SKU.</param>
    /// <param name="name">The name.</param>
    /// <param name="price">The list price.</param>
    /// <returns>The product, or every validation error.</returns>
    public static Result<Product> Create(string sku, string name, decimal price)
    {
        Result<Sku> validSku = Sku.Create(sku);
        string trimmed = name?.Trim() ?? string.Empty;
        Result valid = ResultExtensions.Combine(
            validSku.ToResult(),
            Result.SuccessIf(trimmed.Length is > 0 and <= NameMaxLength, ProductErrors.InvalidName),
            Result.SuccessIf(price > 0, ProductErrors.InvalidPrice));
        return valid.IsFailure
            ? Result<Product>.Failure(valid.Errors)
            : new Product(ProductId.New(), validSku.Value, trimmed, price);
    }

    /// <summary>
    /// Records units sold by a confirmed order.
    /// </summary>
    /// <param name="quantity">The units, at least 1.</param>
    public void RecordSale(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        UnitsSold += quantity;
    }
}
