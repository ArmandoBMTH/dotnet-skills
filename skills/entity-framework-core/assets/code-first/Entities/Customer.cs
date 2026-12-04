namespace MyApp.Data;

/// <summary>
/// Represents a customer who places orders.
/// </summary>
public sealed class Customer
{
    /// <summary>
    /// Gets or sets the identifier of the customer.
    /// </summary>
    /// <remarks>
    /// It has no initializer so that EF generates the key with the provider's best algorithm
    /// (sequential GUID for SQL Server, UUIDv7 for PostgreSQL).
    /// </remarks>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the name of the customer.
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the account number of the customer, assigned by the business.
    /// </summary>
    public required string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the email address of the customer, if known.
    /// </summary>
    public string? Email { get; set; }

    /// <summary>
    /// Gets the orders placed by the customer.
    /// </summary>
    public List<Order> Orders { get; } = [];
}
