using System.Net.ServerSentEvents;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using MyApp.ServerSentEvents;

namespace Sample.Orders;

/// <summary>
/// Maps the order status stream: each user receives the changes of their own orders and the announcements for everyone.
/// </summary>
public static class OrderEndpoints
{
    /// <summary>
    /// The name of the order stream hub.
    /// </summary>
    public const string StreamName = "orders";

    /// <summary>
    /// The rate limiting policy that caps open streams per user.
    /// </summary>
    public const string StreamConnectionsPolicy = "order-stream-connections";

    extension(IEndpointRouteBuilder endpoints)
    {
        /// <summary>
        /// Maps the stream and the current stream position, which clients read together with their snapshot.
        /// </summary>
        /// <returns>The route group.</returns>
        public RouteGroupBuilder MapOrders()
        {
            RouteGroupBuilder group = endpoints.MapGroup("/api/orders").RequireAuthorization();

            group.MapGet("/events", StreamEvents)
                .WithServerSentEvents()
                .RequireRateLimiting(StreamConnectionsPolicy);

            group.MapGet("/events/position", ([FromKeyedServices(StreamName)] SseEventHub hub) =>
                TypedResults.Ok(new StreamPosition(hub.LastEventId)));

            return group;
        }
    }

    private static Results<ServerSentEventsResult<string>, ValidationProblem> StreamEvents(
        HttpRequest request,
        ClaimsPrincipal user,
        [FromKeyedServices(StreamName)] SseEventHub hub,
        SseConnectionPolicy connectionPolicy)
    {
        // Validation and authorization happen before the stream starts: afterwards the status code is already 200.
        if (!LastEventId.TryRead(request, out string? lastEventId))
        {
            return LastEventId.ToValidationProblem(request);
        }

        // The "sub" claim when inbound claim mapping is off (dotnet-auth0); NameIdentifier with the default mapping.
        string userId = (user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier))!;
        IAsyncEnumerable<SseItem<string>> events =
            hub.StreamAsync(lastEventId, sseEvent => sseEvent.Audience is null || sseEvent.Audience == userId);
        return TypedResults.ServerSentEvents(connectionPolicy.Apply(events));
    }
}
