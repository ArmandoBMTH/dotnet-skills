using System.Text.Json.Serialization;

namespace MyApp.Sales.Infrastructure;

/// <summary>
/// Rate quote as returned by the carrier's HTTP API.
/// </summary>
/// <remarks>
/// Mirrors the external JSON contract. Property names follow .NET conventions and
/// <see cref="JsonPropertyNameAttribute"/> keeps the wire names of the carrier.
/// Do not use this type outside the infrastructure layer.
/// </remarks>
internal sealed class CarrierRateResponse
{
    /// <summary>
    /// Gets the carrier's service code.
    /// </summary>
    [JsonPropertyName("service_code")]
    public required string ServiceCode { get; init; }

    /// <summary>
    /// Gets the price in minor units (cents).
    /// </summary>
    [JsonPropertyName("amount_minor")]
    public required long AmountMinor { get; init; }

    /// <summary>
    /// Gets the ISO 4217 currency code.
    /// </summary>
    [JsonPropertyName("currency")]
    public required string Currency { get; init; }

    /// <summary>
    /// Gets the estimated transit time in business days, when the carrier provides it.
    /// </summary>
    [JsonPropertyName("eta_days")]
    public int? EstimatedTransitDays { get; init; }
}
