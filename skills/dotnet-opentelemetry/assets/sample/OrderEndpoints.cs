using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Http.HttpResults;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Sample.Orders;

/// <summary>
/// The order endpoints of the sample and the inventory endpoint it calls (another service in a real system).
/// </summary>
public static class OrderEndpoints
{
    private const string LogCategory = "Sample.Orders.Shipments";

    extension(IEndpointRouteBuilder endpoints)
    {
        /// <summary>
        /// Maps the endpoints.
        /// </summary>
        /// <returns>The same builder, for chaining.</returns>
        public IEndpointRouteBuilder MapOrders()
        {
            endpoints.MapPost("/api/orders/{orderId}/shipments", ShipAsync);
            endpoints.MapPost("/api/inventory/{orderId}/reservations", (Guid orderId) =>
                TypedResults.Ok(new Reservation(orderId, Items: 3)));
            endpoints.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
            return endpoints;
        }
    }

    private static async Task<Results<Accepted<ShipmentAccepted>, ProblemHttpResult>> ShipAsync(
        Guid orderId,
        InventoryClient inventory,
        ShipmentBus bus,
        ILoggerFactory loggerFactory,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        // A span of our own around the business operation; HTTP server and client spans come from the instrumentation.
        ILogger logger = loggerFactory.CreateLogger(LogCategory);
        using Activity? activity = OrderTelemetry.Source.StartActivity("request shipment");
        activity?.SetTag("order.id", orderId);

        Reservation? reservation;
        try
        {
            reservation = await inventory.ReserveAsync(orderId, cancellationToken);
        }
        catch (Exception exception) when (IsOutage(exception))
        {
            // An outage is not a refusal: 503 with Retry-After, so clients back off. A service with several dependencies
            // maps this once, in the exception handler of dotnet-resilience, instead of in each endpoint.
            OrderTelemetry.ShipmentsRequested.Add(1, new KeyValuePair<string, object?>("outcome", "unavailable"));
            response.Headers.RetryAfter = "5";
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: "A service this operation depends on is unavailable; try again later.");
        }

        if (reservation is null)
        {
            OrderTelemetry.ShipmentsRequested.Add(1, new KeyValuePair<string, object?>("outcome", "rejected"));
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "The inventory could not reserve the order.");
        }

        await bus.EnqueueAsync(orderId, cancellationToken);
        OrderTelemetry.ShipmentsRequested.Add(1, new KeyValuePair<string, object?>("outcome", "accepted"));
        OrderTelemetry.ShipmentRequested(logger, orderId, reservation.Items);
        return TypedResults.Accepted((string?)null, new ShipmentAccepted(orderId, Activity.Current?.TraceId.ToString()));
    }

    // No answer, a timeout, an open circuit, or a 408, 429 or 5xx: the dependency is unavailable. Any other status is an
    // answer this service does not expect (a bug or a contract change) and stays a 500.
    private static bool IsOutage(Exception exception) => exception switch
    {
        TimeoutRejectedException or BrokenCircuitException => true,
        HttpRequestException { StatusCode: null } => true,
        HttpRequestException { StatusCode: { } status } => status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500,
        _ => false,
    };
}

/// <summary>
/// The inventory reservation returned by the inventory service.
/// </summary>
/// <param name="OrderId">The order identifier.</param>
/// <param name="Items">The number of items reserved.</param>
public sealed record Reservation(Guid OrderId, int Items);

/// <summary>
/// The response of an accepted shipment, with the trace identifier the client can quote.
/// </summary>
/// <param name="OrderId">The order identifier.</param>
/// <param name="TraceId">The 32-character trace identifier of the request.</param>
public sealed record ShipmentAccepted(Guid OrderId, string? TraceId);

/// <summary>
/// Calls the inventory service; <see cref="HttpClient"/> adds the <c>traceparent</c> header to every request.
/// </summary>
/// <param name="httpClient">The client configured with the inventory base address.</param>
/// <param name="logger">The logger.</param>
public sealed class InventoryClient(HttpClient httpClient, ILogger<InventoryClient> logger)
{
    /// <summary>
    /// Reserves the items of an order.
    /// </summary>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The reservation, or <see langword="null"/> when the inventory refused it (409 or 422).</returns>
    /// <exception cref="HttpRequestException">Any other unsuccessful status: an outage or an unexpected answer.</exception>
    public async Task<Reservation?> ReserveAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await httpClient.PostAsync(new Uri($"api/inventory/{orderId}/reservations", UriKind.Relative), content: null, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            OrderTelemetry.ReservationFailed(logger, orderId, (int)response.StatusCode);

            // Only a refusal is an answer the caller reports as a conflict; an outage must not look like one.
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
        }

        return await response.Content.ReadFromJsonAsync<Reservation>(cancellationToken);
    }
}
