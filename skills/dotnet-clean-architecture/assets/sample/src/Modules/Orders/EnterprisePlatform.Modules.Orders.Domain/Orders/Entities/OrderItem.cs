namespace EnterprisePlatform.Modules.Orders.Domain.Orders.Entities;

/// <summary>
/// A line of an order, with a snapshot of the product's name and price when the order was placed: the catalog may change
/// them later without changing past orders.
/// </summary>
public sealed class OrderItem : Entity<Guid>
{
    /// <summary>
    /// The largest quantity of one line.
    /// </summary>
    public const int MaxQuantity = 1000;

    /// <summary>
    /// The maximum length of <see cref="ProductName"/>.
    /// </summary>
    public const int ProductNameMaxLength = 200;

    internal OrderItem(Guid productId, string productName, decimal unitPrice, int quantity)
        : base(Guid.CreateVersion7())
    {
        ProductId = productId;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    // For EF Core.
    private OrderItem() => ProductName = null!;

    /// <summary>
    /// Gets the catalog product, referenced by identifier only (another module's aggregate).
    /// </summary>
    public Guid ProductId { get; private set; }

    /// <summary>
    /// Gets the product name when the order was placed.
    /// </summary>
    public string ProductName { get; private set; }

    /// <summary>
    /// Gets the unit price when the order was placed.
    /// </summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>
    /// Gets the quantity.
    /// </summary>
    public int Quantity { get; private set; }

    /// <summary>
    /// Gets the line total.
    /// </summary>
    public decimal Total => UnitPrice * Quantity;
}
