using EnterprisePlatform.Modules.Orders.Domain.Orders.Entities;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Enumerations;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Events;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Rules;
using EnterprisePlatform.Modules.Orders.Domain.Orders.ValueObjects;

namespace EnterprisePlatform.Modules.Orders.Domain.Orders;

/// <summary>
/// A customer's order: its lines, delivery address and status. Prices are copied from the catalog when the order is
/// placed.
/// </summary>
public sealed class Order : AggregateRoot<OrderId>
{
    /// <summary>
    /// The largest number of lines.
    /// </summary>
    public const int MaxLines = 50;

    /// <summary>
    /// The maximum length of <see cref="CustomerId"/>.
    /// </summary>
    public const int CustomerIdMaxLength = 200;

    private readonly List<OrderItem> _items = [];

    private Order(OrderId id, string customerId, ShippingAddress shippingAddress, DateTimeOffset createdAt)
        : base(id)
    {
        CustomerId = customerId;
        ShippingAddress = shippingAddress;
        Status = OrderStatus.Pending;
        CreatedAt = createdAt;
    }

    // For EF Core.
    private Order()
    {
        CustomerId = null!;
        ShippingAddress = null!;
        Status = null!;
    }

    /// <summary>
    /// Gets the customer (the identity provider's subject).
    /// </summary>
    public string CustomerId { get; private set; }

    /// <summary>
    /// Gets the delivery address.
    /// </summary>
    public ShippingAddress ShippingAddress { get; private set; }

    /// <summary>
    /// Gets the status.
    /// </summary>
    public OrderStatus Status { get; private set; }

    /// <summary>
    /// Gets when the order was placed.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the lines.
    /// </summary>
    public IReadOnlyList<OrderItem> Items => _items;

    /// <summary>
    /// Gets the order total.
    /// </summary>
    public decimal Total => _items.Sum(item => item.Total);

    /// <summary>
    /// Places an order.
    /// </summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="shippingAddress">The delivery address.</param>
    /// <param name="lines">The lines: product, its name and price now, and the quantity.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The pending order, or every rule it breaks.</returns>
    public static Result<Order> Create(
        string customerId,
        ShippingAddress shippingAddress,
        IReadOnlyList<(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity)> lines,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentNullException.ThrowIfNull(shippingAddress);
        ArgumentNullException.ThrowIfNull(lines);
        Result valid = ResultExtensions.Combine(
            Result.SuccessIf(lines.Count > 0, OrderErrors.NoLines),
            Result.SuccessIf(lines.Count <= MaxLines, OrderErrors.TooManyLines),
            Result.SuccessIf(lines.All(line => line.Quantity is > 0 and <= OrderItem.MaxQuantity), OrderErrors.InvalidQuantity),
            Result.SuccessIf(lines.Select(line => line.ProductId).Distinct().Count() == lines.Count, OrderErrors.DuplicateProduct));
        if (valid.IsFailure)
        {
            return Result<Order>.Failure(valid.Errors);
        }

        Order order = new(OrderId.New(), customerId, shippingAddress, now);
        order._items.AddRange(lines.Select(line => new OrderItem(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity)));
        order.Raise(new OrderCreatedDomainEvent(now, order.Id, [.. lines.Select(line => (line.ProductId, line.Quantity))]));
        return order;
    }

    /// <summary>
    /// Cancels a pending order.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>Success, or <see cref="OrderErrors.NotPending"/>.</returns>
    public Result Cancel(DateTimeOffset now)
    {
        Result allowed = Check(new OrderMustBePendingRule(Status));
        if (allowed.IsFailure)
        {
            return allowed;
        }

        Status = OrderStatus.Cancelled;
        Raise(new OrderCancelledDomainEvent(now, Id));
        return Result.Success();
    }

    /// <summary>
    /// Confirms a pending order.
    /// </summary>
    /// <returns>Success, or <see cref="OrderErrors.NotPending"/>.</returns>
    public Result Confirm()
    {
        Result allowed = Check(new OrderMustBePendingRule(Status));
        if (allowed.IsSuccess)
        {
            Status = OrderStatus.Confirmed;
        }

        return allowed;
    }
}
