using System.Net;
using MyApp.Resilience.Http;

namespace Sample.Orders;

/// <summary>
/// The stock available for a product.
/// </summary>
/// <param name="Sku">The product's stock-keeping unit.</param>
/// <param name="Available">The units that can be ordered.</param>
public sealed record Availability(string Sku, int Available);

/// <summary>
/// A request to hold stock for an order.
/// </summary>
/// <param name="OrderId">The order that holds the stock.</param>
/// <param name="Sku">The product.</param>
/// <param name="Quantity">The units to hold.</param>
public sealed record ReservationRequest(Guid OrderId, string Sku, int Quantity);

/// <summary>
/// The inventory service, an outbound HTTP dependency.
/// </summary>
public interface IInventoryClient
{
    /// <summary>
    /// Reads the stock of a product; retried after transient failures (GET is idempotent).
    /// </summary>
    /// <param name="sku">The product.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The availability, or <see langword="null"/> when the product does not exist.</returns>
    Task<Availability?> GetAvailabilityAsync(string sku, CancellationToken cancellationToken);

    /// <summary>
    /// Holds stock for an order. The order identifier is the idempotency key, so retries and a repeated order request
    /// hold the stock once.
    /// </summary>
    /// <param name="reservation">The reservation.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>A task that completes when the stock is held.</returns>
    Task ReserveAsync(ReservationRequest reservation, CancellationToken cancellationToken);
}

/// <summary>
/// Calls the inventory service through the resilient <see cref="HttpClient"/> registered for it.
/// </summary>
/// <param name="httpClient">The client with the base address and resilience pipeline.</param>
public sealed class InventoryClient(HttpClient httpClient) : IInventoryClient
{
    /// <inheritdoc />
    public async Task<Availability?> GetAvailabilityAsync(string sku, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await httpClient.GetAsync($"api/stock/{Uri.EscapeDataString(sku)}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        DependencyUnavailableException.ThrowIfUnavailable(response, "inventory");
        return await response.Content.ReadFromJsonAsync<Availability>(cancellationToken);
    }

    /// <inheritdoc />
    public async Task ReserveAsync(ReservationRequest reservation, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "api/reservations")
        {
            Content = JsonContent.Create(reservation),
        }.WithIdempotencyKey(reservation.OrderId.ToString("D"));

        using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);
        DependencyUnavailableException.ThrowIfUnavailable(response, "inventory");
    }
}
