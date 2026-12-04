using System.Net.Http.Json;

namespace MyApp.Sales.Infrastructure;

/// <summary>
/// Typed HTTP client for the carrier's rating API.
/// </summary>
/// <param name="httpClient">The client configured with the carrier's base address.</param>
public sealed class CarrierClient(HttpClient httpClient)
{
    /// <summary>
    /// Gets the available shipping quotes for a postal code.
    /// </summary>
    /// <param name="postalCode">The destination postal code.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The quotes offered by the carrier; empty when none is available.</returns>
    public async Task<IReadOnlyList<ShippingQuote>> GetQuotesAsync(
        string postalCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(postalCode);

        Uri requestUri = new($"rates?postal_code={Uri.EscapeDataString(postalCode)}", UriKind.Relative);
        CarrierRateResponse[]? rates = await httpClient.GetFromJsonAsync<CarrierRateResponse[]>(
            requestUri,
            cancellationToken);

        return rates is null ? [] : [.. rates.Select(static rate => rate.ToShippingQuote())];
    }
}
