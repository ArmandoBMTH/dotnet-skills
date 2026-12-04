namespace MyApp.Sales.Domain;

/// <summary>
/// A customer order and its lines.
/// </summary>
/// <remarks>
/// The lines are exposed as a read-only view; use <see cref="AddLine(string, int, decimal)"/>
/// so that the business rules are always applied.
/// </remarks>
public sealed class Order
{
    /// <summary>
    /// Maximum number of lines accepted in a single order.
    /// </summary>
    public const int MaxLines = 200;

    private readonly List<OrderLine> _lines = [];

    // Required by the persistence framework to materialize existing rows.
    private Order()
    {
    }

    /// <summary>
    /// Gets the identifier of the order.
    /// </summary>
    public Guid Id { get; private init; }

    /// <summary>
    /// Gets the business number shown to customers.
    /// </summary>
    public string Number { get; private init; } = string.Empty;

    /// <summary>
    /// Gets the identifier of the customer who owns the order.
    /// </summary>
    public Guid CustomerId { get; private init; }

    /// <summary>
    /// Gets the current lifecycle state.
    /// </summary>
    public OrderStatus Status { get; private set; } = OrderStatus.Draft;

    /// <summary>
    /// Gets or sets free-text notes; surrounding white space is removed.
    /// </summary>
    public string? Notes
    {
        get;
        set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>
    /// Gets the lines of the order.
    /// </summary>
    public IReadOnlyList<OrderLine> Lines => _lines;

    /// <summary>
    /// Gets the sum of all line totals.
    /// </summary>
    public decimal Total => _lines.Sum(static line => line.Total);

    /// <summary>
    /// Creates a new draft order.
    /// </summary>
    /// <param name="number">The business number shown to customers.</param>
    /// <param name="customerId">The identifier of the customer who owns the order.</param>
    /// <returns>A new order in the <see cref="OrderStatus.Draft"/> state.</returns>
    /// <exception cref="ArgumentException"><paramref name="number"/> is empty or white space.</exception>
    public static Order Create(string number, Guid customerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);

        return new Order
        {
            // UUIDv7 is time-ordered, so PostgreSQL index inserts stay sequential. On SQL Server,
            // let EF Core generate the key instead (see the entity-framework-core skill).
            Id = Guid.CreateVersion7(),
            Number = number,
            CustomerId = customerId,
        };
    }

    /// <summary>
    /// Adds a product to the order.
    /// </summary>
    /// <param name="sku">The stock keeping unit of the product.</param>
    /// <param name="quantity">The number of units; must be positive.</param>
    /// <param name="unitPrice">The price of one unit.</param>
    /// <exception cref="InvalidOperationException">
    /// The order is not a draft or already has <see cref="MaxLines"/> lines.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quantity"/> is zero or negative.</exception>
    public void AddLine(string sku, int quantity, decimal unitPrice)
    {
        if (Status != OrderStatus.Draft)
        {
            throw new InvalidOperationException($"Lines can only be added to draft orders; the order is {Status}.");
        }

        if (_lines.Count == MaxLines)
        {
            throw new InvalidOperationException($"An order cannot have more than {MaxLines} lines.");
        }

        _lines.Add(new OrderLine { Sku = sku, Quantity = quantity, UnitPrice = unitPrice });
    }

    /// <summary>
    /// Submits the order.
    /// </summary>
    /// <returns><see langword="true"/> if the order changed to <see cref="OrderStatus.Placed"/>; otherwise, <see langword="false"/>.</returns>
    public bool TryPlace()
    {
        if (Status != OrderStatus.Draft || _lines.Count == 0)
        {
            return false;
        }

        Status = OrderStatus.Placed;
        return true;
    }
}
