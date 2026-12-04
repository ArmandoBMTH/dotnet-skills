namespace MyApp.Sales.Infrastructure;

/// <summary>
/// Shipping price offered to the customer.
/// </summary>
/// <param name="ServiceCode">The carrier's service code.</param>
/// <param name="Amount">The price in major units.</param>
/// <param name="Currency">The ISO 4217 currency code.</param>
/// <param name="TransitDays">The estimated transit time in business days, if known.</param>
public sealed record ShippingQuote(string ServiceCode, decimal Amount, string Currency, int? TransitDays);
