namespace EnterprisePlatform.Modules.Orders.Domain.Orders.Enumerations;

/// <summary>
/// The life cycle of an order. Stored by identifier: never renumber a value.
/// </summary>
public sealed class OrderStatus : Enumeration<OrderStatus>
{
    /// <summary>
    /// Placed and waiting for confirmation.
    /// </summary>
    public static readonly OrderStatus Pending = new(1, nameof(Pending));

    /// <summary>
    /// Confirmed; it can no longer be cancelled by the customer.
    /// </summary>
    public static readonly OrderStatus Confirmed = new(2, nameof(Confirmed));

    /// <summary>
    /// Cancelled before confirmation.
    /// </summary>
    public static readonly OrderStatus Cancelled = new(3, nameof(Cancelled));

    private OrderStatus(int id, string name)
        : base(id, name)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the order can still change.
    /// </summary>
    public bool IsPending => this == Pending;
}
