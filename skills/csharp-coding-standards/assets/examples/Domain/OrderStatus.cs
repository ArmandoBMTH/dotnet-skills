namespace MyApp.Sales.Domain;

/// <summary>
/// Lifecycle states of an <see cref="Order"/>.
/// </summary>
public enum OrderStatus
{
    /// <summary>The order is being edited and has not been submitted.</summary>
    Draft = 0,

    /// <summary>The customer submitted the order.</summary>
    Placed = 1,

    /// <summary>The order was shipped to the customer.</summary>
    Shipped = 2,

    /// <summary>The order was canceled before shipping.</summary>
    Canceled = 3,
}
