using EnterprisePlatform.Modules.Orders.Domain.Orders.Entities;

namespace EnterprisePlatform.Modules.Orders.Domain.Orders;

/// <summary>
/// The expected failures of the order aggregate, with stable codes. Broken business rules are failures (422); malformed
/// input is rejected before, by the validator (400).
/// </summary>
public static class OrderErrors
{
    /// <summary>
    /// The order has no lines.
    /// </summary>
    public static readonly Error NoLines = Error.Failure("Order.NoLines", "The order must have at least one line.");

    /// <summary>
    /// The order has too many lines.
    /// </summary>
    public static readonly Error TooManyLines = Error.Failure("Order.TooManyLines", $"The order may have up to {Order.MaxLines} lines.");

    /// <summary>
    /// A quantity is out of range.
    /// </summary>
    public static readonly Error InvalidQuantity = Error.Failure("Order.InvalidQuantity", $"Each quantity must be between 1 and {OrderItem.MaxQuantity}.");

    /// <summary>
    /// The same product appears in two lines.
    /// </summary>
    public static readonly Error DuplicateProduct = Error.Failure("Order.DuplicateProduct", "Each product may appear in one line only.");

    /// <summary>
    /// A line refers to a product the catalog does not have.
    /// </summary>
    public static readonly Error UnknownProduct = Error.Failure("Order.UnknownProduct", "A line refers to a product that does not exist.");

    /// <summary>
    /// No order has the identifier, or it belongs to another customer.
    /// </summary>
    public static readonly Error NotFound = Error.NotFound("Order.NotFound", "The order does not exist.");

    /// <summary>
    /// Only a pending order can be cancelled or confirmed.
    /// </summary>
    public static readonly Error NotPending = Error.Conflict("Order.NotPending", "Only a pending order can change its status.");
}
