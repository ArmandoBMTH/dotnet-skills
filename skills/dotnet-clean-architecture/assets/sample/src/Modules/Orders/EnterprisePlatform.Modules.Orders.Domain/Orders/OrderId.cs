namespace EnterprisePlatform.Modules.Orders.Domain.Orders;

/// <summary>
/// The identifier of an order.
/// </summary>
/// <param name="Value">The underlying value.</param>
public readonly record struct OrderId(Guid Value)
{
    /// <summary>
    /// Creates a new, time-ordered identifier.
    /// </summary>
    /// <returns>The identifier.</returns>
    public static OrderId New() => new(Guid.CreateVersion7());
}
