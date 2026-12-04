using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using MyApp.Resilience.Data;

namespace Sample.Orders;

/// <summary>
/// The body of an order request.
/// </summary>
/// <param name="Sku">The product.</param>
/// <param name="Quantity">The units, from 1 to 1000.</param>
public sealed record PlaceOrderRequest(
    [property: Required, StringLength(50, MinimumLength = 1)] string Sku,
    [property: Range(1, 1000)] int Quantity);

/// <summary>
/// An accepted order.
/// </summary>
/// <param name="Id">The order identifier.</param>
/// <param name="Sku">The product.</param>
/// <param name="Quantity">The units.</param>
public sealed record OrderResponse(Guid Id, string Sku, int Quantity)
{
    internal static OrderResponse From(Order order) => new(order.Id, order.Sku, order.Quantity);
}

/// <summary>
/// Maps the order endpoints.
/// </summary>
public static class OrderEndpoints
{
    private const string CreateOrderScope = "create-order";

    private static readonly string[] s_conflictingRepeatCodes = ["Order.ConflictingRepeat"];

    // A catalogued problem type and a stable code (dotnet-problem-details); with the Result pattern this is
    // Error.Conflict("Order.ConflictingRepeat", ...).ToHttpResult(). A new instance per response: the problem details
    // service adds traceId and instance to it.
    private static ProblemHttpResult ConflictingRepeat() => TypedResults.Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "The order already exists with other content.",
        type: "https://api.example.com/problems/Order.ConflictingRepeat",
        extensions: new Dictionary<string, object?> { ["errorCodes"] = s_conflictingRepeatCodes });

    /// <summary>
    /// Maps <c>PUT /api/orders/{id}</c>, <c>GET /api/orders/{id}</c> and <c>GET /api/products/{sku}/availability</c>.
    /// </summary>
    /// <param name="app">The route builder.</param>
    /// <returns>The same route builder.</returns>
    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/orders/{id}", PlaceOrderAsync);
        app.MapGet("/api/orders/{id}", GetOrderAsync);
        app.MapGet("/api/products/{sku}/availability", GetAvailabilityAsync);
        return app;
    }

    // PUT with a client-chosen identifier is idempotent: clients, proxies and their resilience pipelines may send it again
    // after a timeout without creating a second order.
    private static async Task<Results<Created<OrderResponse>, Ok<OrderResponse>, ProblemHttpResult>> PlaceOrderAsync(
        Guid id,
        PlaceOrderRequest request,
        OrdersDbContext db,
        IInventoryClient inventory,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (await db.Orders.AsNoTracking().FirstOrDefaultAsync(order => order.Id == id, cancellationToken) is { } existing)
        {
            return SameOrder(existing, request);
        }

        // The external call comes first and uses the order id as its idempotency key: if the local save fails, the
        // client's next attempt reserves again with the same key, and the inventory service applies it once.
        await inventory.ReserveAsync(new ReservationRequest(id, request.Sku, request.Quantity), cancellationToken);

        Order order = new() { Id = id, Sku = request.Sku, Quantity = request.Quantity, CreatedAt = timeProvider.GetUtcNow() };
        db.Orders.Add(order);
        db.PendingNotifications.Add(new PendingNotification { OrderId = id });
        if (await db.SaveChangesOnceAsync(CreateOrderScope, id.ToString("D"), timeProvider, cancellationToken))
        {
            return TypedResults.Created($"/api/orders/{id:D}", OrderResponse.From(order));
        }

        // A concurrent request with the same identifier committed first.
        Order winner = await db.Orders.AsNoTracking().FirstAsync(item => item.Id == id, cancellationToken);
        return SameOrder(winner, request);
    }

    private static Results<Created<OrderResponse>, Ok<OrderResponse>, ProblemHttpResult> SameOrder(Order existing, PlaceOrderRequest request) =>
        existing.Sku == request.Sku && existing.Quantity == request.Quantity
            ? TypedResults.Ok(OrderResponse.From(existing))
            : ConflictingRepeat();

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetOrderAsync(Guid id, OrdersDbContext db, CancellationToken cancellationToken) =>
        await db.Orders.AsNoTracking().FirstOrDefaultAsync(order => order.Id == id, cancellationToken) is { } order
            ? TypedResults.Ok(OrderResponse.From(order))
            : TypedResults.NotFound();

    private static async Task<Results<Ok<Availability>, NotFound>> GetAvailabilityAsync(
        [StringLength(50, MinimumLength = 1)] string sku,
        IInventoryClient inventory,
        CancellationToken cancellationToken) =>
        await inventory.GetAvailabilityAsync(sku, cancellationToken) is { } availability
            ? TypedResults.Ok(availability)
            : TypedResults.NotFound();
}
