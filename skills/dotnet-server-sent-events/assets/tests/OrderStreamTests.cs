using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sample.Orders;

namespace MyApp.ServerSentEvents.Tests;

public sealed class OrderStreamTests(OrdersAppFactory app) : IClassFixture<OrdersAppFactory>
{
    private readonly OrderStatusNotifier _notifier = app.Services.GetRequiredService<OrderStatusNotifier>();

    [Fact]
    public async Task Stream_Opens_WithEventStreamHeadersAndAnImmediateFirstEvent()
    {
        await using OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(NewUser());

        Assert.Equal(HttpStatusCode.OK, stream.Response.StatusCode);
        Assert.Equal("text/event-stream", stream.Response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no", stream.Response.Headers.GetValues("X-Accel-Buffering").Single());
        SseItem<string> first = await stream.NextAsync(skipHeartbeats: false);
        Assert.Equal("heartbeat", first.EventType);
        Assert.NotNull(first.ReconnectionInterval);
        Assert.Equal("ready", (await stream.NextAsync()).EventType);
    }

    [Fact]
    public async Task Stream_StatusChanged_ReachesOnlyTheOwnerOfTheOrder()
    {
        string alice = NewUser();
        await using OrdersAppFactory.StreamConnection aliceStream = await app.OpenStreamAsync(alice);
        await using OrdersAppFactory.StreamConnection bobStream = await app.OpenStreamAsync(NewUser());
        await aliceStream.NextAsync();
        await bobStream.NextAsync();

        _notifier.StatusChanged(alice, Guid.NewGuid(), "Shipped");
        _notifier.Announce("Maintenance at 22:00 UTC");

        Assert.Equal(OrderStatusNotifier.StatusChangedEventType, (await aliceStream.NextAsync()).EventType);
        Assert.Equal(OrderStatusNotifier.AnnouncementEventType, (await aliceStream.NextAsync()).EventType);
        Assert.Equal(OrderStatusNotifier.AnnouncementEventType, (await bobStream.NextAsync()).EventType);
    }

    [Fact]
    public async Task Reconnect_WithLastEventIdHeader_ReplaysTheMissedEvents()
    {
        string alice = NewUser();
        string seen = _notifier.StatusChanged(alice, Guid.NewGuid(), "Paid");
        string missed = _notifier.StatusChanged(alice, Guid.NewGuid(), "Shipped");

        await using OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(alice, lastEventIdHeader: seen);

        SseItem<string> replayed = await stream.NextAsync();
        Assert.Equal(missed, replayed.EventId);
        Assert.Contains("\"status\":\"Shipped\"", replayed.Data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FirstConnection_FromTheSnapshotPosition_LosesNoEvent()
    {
        string alice = NewUser();
        using HttpClient client = app.CreateClient();
        client.DefaultRequestHeaders.Add(OrdersAppFactory.UserHeader, alice);
        StreamPosition? position = await client.GetFromJsonAsync<StreamPosition>("/api/orders/events/position", TestContext.Current.CancellationToken);
        string published = _notifier.StatusChanged(alice, Guid.NewGuid(), "Packed");

        await using OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(alice, query: $"?lastEventId={position!.LastEventId}");

        Assert.Equal(published, (await stream.NextAsync()).EventId);
    }

    [Fact]
    public async Task Stream_InvalidLastEventIdHeader_Returns400WithTheHeaderAndTheErrorCode()
    {
        await using OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(NewUser(), lastEventIdHeader: "not valid!");

        Assert.Equal(HttpStatusCode.BadRequest, stream.Response.StatusCode);
        JsonElement problem = await stream.Response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.True(problem.GetProperty("errors").TryGetProperty(LastEventId.HeaderName, out _));
        Assert.Equal(LastEventId.InvalidErrorCode, problem.GetProperty("errorCodes")[0].GetString());
    }

    [Fact]
    public async Task Stream_InvalidLastEventIdQuery_ReportsTheQueryParameter()
    {
        await using OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(NewUser(), query: "?lastEventId=not%20valid");

        Assert.Equal(HttpStatusCode.BadRequest, stream.Response.StatusCode);
        JsonElement problem = await stream.Response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.True(problem.GetProperty("errors").TryGetProperty(LastEventId.QueryParameterName, out _));
    }

    [Fact]
    public async Task Stream_Anonymous_Returns401InsteadOfARedirect()
    {
        await using OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(userId: null);

        Assert.Equal(HttpStatusCode.Unauthorized, stream.Response.StatusCode);
    }

    [Fact]
    public async Task Stream_MoreOpenStreamsThanAllowed_Returns429()
    {
        string alice = NewUser();
        List<OrdersAppFactory.StreamConnection> open = [];
        try
        {
            for (int index = 0; index < 3; index++)
            {
                OrdersAppFactory.StreamConnection stream = await app.OpenStreamAsync(alice);
                open.Add(stream);
                await stream.NextAsync();
            }

            await using OrdersAppFactory.StreamConnection rejected = await app.OpenStreamAsync(alice);

            // A browser only sees the status code: EventSource does not accept problem+json.
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.Response.StatusCode);
        }
        finally
        {
            foreach (OrdersAppFactory.StreamConnection stream in open)
            {
                await stream.DisposeAsync();
            }
        }
    }

    private static string NewUser() => $"user-{Guid.NewGuid():N}";
}
