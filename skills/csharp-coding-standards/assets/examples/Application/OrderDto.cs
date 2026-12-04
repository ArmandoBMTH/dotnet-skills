namespace MyApp.Sales.Application;

/// <summary>
/// Read model of an order returned to clients.
/// </summary>
/// <param name="Id">The identifier of the order.</param>
/// <param name="Number">The business number shown to customers.</param>
/// <param name="Status">The current lifecycle state, as text.</param>
/// <param name="Total">The sum of all line totals.</param>
/// <param name="Lines">The lines of the order.</param>
public sealed record OrderDto(
    Guid Id,
    string Number,
    string Status,
    decimal Total,
    IReadOnlyList<OrderLineDto> Lines);
