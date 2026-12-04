namespace MyApp.Sales.Application;

/// <summary>
/// Read model of an order line.
/// </summary>
/// <param name="Sku">The stock keeping unit of the product.</param>
/// <param name="Quantity">The number of units ordered.</param>
/// <param name="UnitPrice">The price of one unit.</param>
public sealed record OrderLineDto(string Sku, int Quantity, decimal UnitPrice);
