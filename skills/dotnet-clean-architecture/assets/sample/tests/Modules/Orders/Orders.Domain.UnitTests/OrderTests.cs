using EnterprisePlatform.Modules.Orders.Domain.Orders;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Enumerations;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Events;
using EnterprisePlatform.Modules.Orders.Domain.Orders.ValueObjects;
using EnterprisePlatform.SharedKernel.Results;

namespace EnterprisePlatform.Modules.Orders.Domain.UnitTests;

// The rules of the order aggregate, without a database: they hold for every caller.
public sealed class OrderTests
{
    private static readonly DateTimeOffset s_now = new(2030, 1, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly ShippingAddress s_address = Address();

    [Fact]
    public void Create_ValidLines_IsPendingWithTheTotalAndRaisesOrderCreated()
    {
        Guid product = Guid.NewGuid();

        Result<Order> placed = Order.Create("customer-1", s_address, [(product, "Lamp", 25m, 2)], s_now);
        Order order = placed.Value;

        Assert.Equal((OrderStatus.Pending, 50m), (order.Status, order.Total));
        OrderCreatedDomainEvent created = Assert.IsType<OrderCreatedDomainEvent>(Assert.Single(order.DomainEvents));
        Assert.Equal([(product, 2)], created.Lines);
    }

    [Fact]
    public void Create_BrokenRules_ReturnsEveryError()
    {
        Guid product = Guid.NewGuid();

        Result<Order> result = Order.Create("customer-1", s_address, [(product, "Lamp", 25m, 0), (product, "Lamp", 25m, 1)], s_now);

        Assert.Equal(["Order.InvalidQuantity", "Order.DuplicateProduct"], result.Errors.Select(error => error.Code));
    }

    [Fact]
    public void Cancel_PendingOrder_IsCancelledAndRaisesOrderCancelled()
    {
        Order order = NewOrder();

        Result cancelled = order.Cancel(s_now);

        Assert.True(cancelled.IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.IsType<OrderCancelledDomainEvent>(Assert.Single(order.DomainEvents));
    }

    [Fact]
    public void Cancel_ConfirmedOrder_ReturnsNotPendingAndChangesNothing()
    {
        Order order = NewOrder();
        Assert.True(order.Confirm().IsSuccess);

        Result cancelled = order.Cancel(s_now);

        Assert.Equal("Order.NotPending", cancelled.Error.Code);
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Empty(order.DomainEvents);
    }

    [Theory]
    [InlineData("", "City", "1", "US")]
    [InlineData("Street", "City", "1", "USA")]
    [InlineData("Street", "City", "1", "1A")]
    public void ShippingAddress_IncompleteOrInvalidCountry_ReturnsInvalidAddress(string street, string city, string postalCode, string country)
    {
        Assert.Equal("Order.InvalidAddress", ShippingAddress.Create(street, city, postalCode, country).Error.Code);
    }

    private static Order NewOrder()
    {
        Result<Order> created = Order.Create("customer-1", s_address, [(Guid.NewGuid(), "Lamp", 25m, 1)], s_now);
        Order order = created.Value;
        order.ClearDomainEvents();
        return order;
    }

    private static ShippingAddress Address()
    {
        Result<ShippingAddress> address = ShippingAddress.Create("Main St 1", "Springfield", "12345", "us");
        return address.Value;
    }
}
