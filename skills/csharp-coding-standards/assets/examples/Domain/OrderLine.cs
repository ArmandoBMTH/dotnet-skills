namespace MyApp.Sales.Domain;

/// <summary>
/// A product and quantity inside an <see cref="Order"/>.
/// </summary>
public sealed class OrderLine
{
    /// <summary>
    /// Gets the identifier of the line.
    /// </summary>
    /// <remarks>
    /// Assigned in code as a time-ordered UUIDv7 (suitable for PostgreSQL). On SQL Server, let
    /// EF Core generate the key instead, because UUIDv7 values fragment its indexes.
    /// </remarks>
    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>
    /// Gets the stock keeping unit of the product.
    /// </summary>
    public required string Sku { get; init; }

    /// <summary>
    /// Gets the number of units ordered.
    /// </summary>
    public required int Quantity
    {
        get;
        init => field = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Quantity must be positive.");
    }

    /// <summary>
    /// Gets the price of one unit at the moment the line was added.
    /// </summary>
    public required decimal UnitPrice { get; init; }

    /// <summary>
    /// Gets the line total (<see cref="Quantity"/> multiplied by <see cref="UnitPrice"/>).
    /// </summary>
    public decimal Total => Quantity * UnitPrice;
}
