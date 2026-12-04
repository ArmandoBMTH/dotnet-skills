namespace MyApp.Sales.Infrastructure;

/// <summary>
/// Translates the carrier contract into application types.
/// </summary>
internal static class CarrierRateMappings
{
    private const decimal MinorUnitsPerMajorUnit = 100m;

    extension(CarrierRateResponse response)
    {
        /// <summary>
        /// Converts the carrier quote into a <see cref="ShippingQuote"/>.
        /// </summary>
        /// <returns>The quote in major currency units.</returns>
        public ShippingQuote ToShippingQuote() => new(
            response.ServiceCode,
            response.AmountMinor / MinorUnitsPerMajorUnit,
            response.Currency.ToUpperInvariant(),
            response.EstimatedTransitDays);
    }
}
