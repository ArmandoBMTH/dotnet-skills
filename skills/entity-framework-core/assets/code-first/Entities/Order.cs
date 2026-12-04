namespace MyApp.Data;

/// <summary>
/// Represents an order placed by a customer.
/// </summary>
public sealed class Order
{
    /// <summary>
    /// Gets or sets the identifier of the order.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the customer who placed the order.
    /// </summary>
    public Guid CustomerId { get; set; }

    /// <summary>
    /// Gets or sets the customer who placed the order.
    /// </summary>
    public Customer? Customer { get; set; }

    /// <summary>
    /// Gets or sets the business number of the order.
    /// </summary>
    public required string Number { get; set; }

    /// <summary>
    /// Gets or sets the total amount of the order.
    /// </summary>
    public decimal Total { get; set; }

    /// <summary>
    /// Gets or sets the moment the order was placed.
    /// </summary>
    /// <remarks>
    /// Store it in UTC; PostgreSQL requires it for <c>timestamp with time zone</c> columns.
    /// </remarks>
    public DateTimeOffset PlacedAt { get; set; }
}
