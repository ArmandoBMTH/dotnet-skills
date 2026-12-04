using MyApp.Sales.Domain;

namespace MyApp.Sales.Application;

/// <summary>
/// Maps orders to read models.
/// </summary>
public static class OrderMappings
{
    extension(Order order)
    {
        /// <summary>
        /// Creates the read model of the order.
        /// </summary>
        /// <returns>A new <see cref="OrderDto"/> with the current state of the order.</returns>
        public OrderDto ToDto() => new(
            order.Id,
            order.Number,
            order.Status.ToString(),
            order.Total,
            [.. order.Lines.Select(ToLineDto)]);
    }

    private static OrderLineDto ToLineDto(OrderLine line) => new(line.Sku, line.Quantity, line.UnitPrice);
}
