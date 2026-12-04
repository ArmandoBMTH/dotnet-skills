using MyApp.Sales.Domain;

namespace MyApp.Sales.Tests;

public sealed class OrderTests
{
    private const string Sku = "SKU-001";

    [Fact]
    public void TryPlace_DraftWithLines_ReturnsTrueAndChangesStatus()
    {
        // Arrange
        Order order = Order.Create("SO-1", Guid.NewGuid());
        order.AddLine(Sku, quantity: 2, unitPrice: 10m);

        // Act
        bool placed = order.TryPlace();

        // Assert
        Assert.True(placed);
        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Fact]
    public void TryPlace_WithoutLines_ReturnsFalse()
    {
        Order order = Order.Create("SO-2", Guid.NewGuid());

        bool placed = order.TryPlace();

        Assert.False(placed);
        Assert.Equal(OrderStatus.Draft, order.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddLine_NonPositiveQuantity_ThrowsArgumentOutOfRangeException(int quantity)
    {
        Order order = Order.Create("SO-3", Guid.NewGuid());

        Assert.Throws<ArgumentOutOfRangeException>(() => order.AddLine(Sku, quantity, unitPrice: 1m));
    }

    [Fact]
    public void Notes_WhiteSpace_IsStoredAsNull()
    {
        Order order = Order.Create("SO-4", Guid.NewGuid());

        order.Notes = "   ";

        Assert.Null(order.Notes);
    }
}
