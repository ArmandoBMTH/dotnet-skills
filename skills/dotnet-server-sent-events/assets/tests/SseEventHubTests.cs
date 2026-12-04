using System.Globalization;
using System.Net.ServerSentEvents;

namespace MyApp.ServerSentEvents.Tests;

public sealed class SseEventHubTests
{
    [Fact]
    public async Task StreamAsync_WithoutPosition_StartsWithReadyEventCarryingTheCurrentPosition()
    {
        SseEventHub hub = NewHub();
        SseEvent published = hub.Publish("changed", "{}");

        List<SseItem<string>> items = await ReadAsync(hub, lastEventId: null, count: 1);

        Assert.Equal("ready", items[0].EventType);
        Assert.Equal(published.Id, items[0].EventId);
    }

    [Fact]
    public async Task StreamAsync_WithKnownPosition_ReplaysOnlyTheLaterEvents()
    {
        SseEventHub hub = NewHub();
        SseEvent first = hub.Publish("changed", "1");
        hub.Publish("changed", "2");
        hub.Publish("changed", "3");

        List<SseItem<string>> items = await ReadAsync(hub, first.Id, count: 2);

        Assert.Equal(["2", "3"], items.Select(item => item.Data));
    }

    [Fact]
    public async Task StreamAsync_PositionOlderThanTheReplayWindow_StartsWithReset()
    {
        SseEventHub hub = NewHub(replayCapacity: 2);
        SseEvent missedForGood = hub.Publish("changed", "1");
        hub.Publish("changed", "2");
        hub.Publish("changed", "3");
        SseEvent latest = hub.Publish("changed", "4");

        List<SseItem<string>> items = await ReadAsync(hub, missedForGood.Id, count: 1);

        Assert.Equal("reset", items[0].EventType);
        Assert.Equal(latest.Id, items[0].EventId);
    }

    [Fact]
    public async Task StreamAsync_PositionJustBeforeTheWindow_ReplaysTheWholeWindow()
    {
        SseEventHub hub = NewHub(replayCapacity: 2);
        SseEvent evicted = hub.Publish("changed", "1");
        hub.Publish("changed", "2");
        hub.Publish("changed", "3");

        List<SseItem<string>> items = await ReadAsync(hub, evicted.Id, count: 2);

        Assert.Equal(["2", "3"], items.Select(item => item.Data));
    }

    [Fact]
    public async Task StreamAsync_ReadyPositionBeforeTheFirstEvent_ReplaysEverythingAfterIt()
    {
        SseEventHub hub = NewHub();
        string readyPosition = (await ReadAsync(hub, lastEventId: null, count: 1))[0].EventId!;
        hub.Publish("changed", "1");
        hub.Publish("changed", "2");

        List<SseItem<string>> items = await ReadAsync(hub, readyPosition, count: 2);

        Assert.Equal(["1", "2"], items.Select(item => item.Data));
    }

    [Fact]
    public async Task Preload_PastEvents_AreReplayableButNotDeliveredToConnectedSubscribers()
    {
        SseEventHub hub = NewHub();
        using SseSubscription connected = hub.Subscribe(hub.LastEventId);
        hub.Preload([new SseEvent("100-0", "changed", "old 1"), new SseEvent("101-0", "changed", "old 2")]);
        hub.Publish(new SseEvent("102-0", "changed", "new"));

        List<SseItem<string>> live = await TakeAsync(connected.ReadAllAsync(TestContext.Current.CancellationToken), 1);
        List<SseItem<string>> replayed = await ReadAsync(hub, "100-0", count: 2);

        Assert.Equal(["new"], live.Select(item => item.Data));
        Assert.Equal(["old 2", "new"], replayed.Select(item => item.Data));
    }

    [Fact]
    public async Task Invalidate_WithOpenSubscribers_DisconnectsThemAndResetsTheirPositions()
    {
        SseEventHub hub = NewHub();
        SseEvent seen = hub.Publish("changed", "1");
        using SseSubscription connected = hub.Subscribe(seen.Id);

        hub.Invalidate();

        Assert.Empty(await TakeAsync(connected.ReadAllAsync(TestContext.Current.CancellationToken), int.MaxValue));
        Assert.Equal("reset", (await ReadAsync(hub, seen.Id, count: 1))[0].EventType);
    }

    [Fact]
    public async Task Subscribe_PositionAheadOfThisInstance_SkipsTheEventsTheClientHas()
    {
        // Ordered numeric identifiers, as a shared log assigns them.
        SseEventHub hub = new(new SseEventHubOptions { IsAfter = (first, second) => long.Parse(first, CultureInfo.InvariantCulture) > long.Parse(second, CultureInfo.InvariantCulture) });
        hub.Publish(new SseEvent("100", "changed", "1"));
        using SseSubscription subscription = hub.Subscribe("102");
        hub.Publish(new SseEvent("101", "changed", "2"));
        hub.Publish(new SseEvent("102", "changed", "3"));
        hub.Publish(new SseEvent("103", "changed", "4"));

        List<SseItem<string>> items = await TakeAsync(subscription.ReadAllAsync(TestContext.Current.CancellationToken), 1);

        Assert.Equal(["4"], items.Select(item => item.Data));
    }

    [Fact]
    public async Task StreamAsync_PositionFromAnotherProcess_StartsWithReset()
    {
        SseEventHub hub = NewHub();
        hub.Publish("changed", "1");

        List<SseItem<string>> items = await ReadAsync(hub, NewHub().Publish("changed", "x").Id, count: 1);

        Assert.Equal("reset", items[0].EventType);
    }

    [Fact]
    public async Task StreamAsync_LiveEvents_ArriveInPublishOrderAfterTheReplay()
    {
        SseEventHub hub = NewHub();
        SseEvent first = hub.Publish("changed", "1");
        hub.Publish("changed", "2");
        using SseSubscription subscription = hub.Subscribe(first.Id);
        hub.Publish("changed", "3");

        List<SseItem<string>> items = await TakeAsync(subscription.ReadAllAsync(TestContext.Current.CancellationToken), 2);

        Assert.Equal(["2", "3"], items.Select(item => item.Data));
    }

    [Fact]
    public async Task Publish_WithFilter_DeliversAndReplaysOnlyMatchingEvents()
    {
        SseEventHub hub = NewHub();
        SseEvent start = hub.Publish("changed", "for everyone");
        hub.Publish("changed", "for bob", audience: "bob");
        hub.Publish("changed", "for alice", audience: "alice");
        using SseSubscription alice = hub.Subscribe(start.Id, ForAudience("alice"));
        hub.Publish("changed", "for bob again", audience: "bob");
        hub.Publish("changed", "for everyone again");

        List<SseItem<string>> items = await TakeAsync(alice.ReadAllAsync(TestContext.Current.CancellationToken), 2);

        Assert.Equal(["for alice", "for everyone again"], items.Select(item => item.Data));
    }

    [Fact]
    public async Task Publish_SubscriberBufferFull_EndsThatSubscriberAndKeepsTheOthers()
    {
        SseEventHub hub = NewHub(subscriberBufferCapacity: 2);
        string position = hub.LastEventId;
        using SseSubscription slow = hub.Subscribe(position);
        using SseSubscription fast = hub.Subscribe(position);
        await using IAsyncEnumerator<SseItem<string>> fastReader = fast.ReadAllAsync(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        List<string> fastItems = [];

        // The fast subscriber reads each event before the next is published; the slow one reads nothing.
        foreach (string data in new[] { "1", "2", "3" })
        {
            hub.Publish("changed", data);
            Assert.True(await fastReader.MoveNextAsync());
            fastItems.Add(fastReader.Current.Data);
        }

        List<SseItem<string>> slowItems = await TakeAsync(slow.ReadAllAsync(TestContext.Current.CancellationToken), int.MaxValue);
        Assert.Equal(["1", "2"], slowItems.Select(item => item.Data));
        Assert.Equal(1, hub.OverflowCount);
        Assert.Equal(["1", "2", "3"], fastItems);
    }

    [Fact]
    public void Dispose_Subscription_RemovesTheSubscriber()
    {
        SseEventHub hub = NewHub();
        SseSubscription subscription = hub.Subscribe(lastEventId: null);
        Assert.Equal(1, hub.SubscriberCount);

        subscription.Dispose();

        Assert.Equal(0, hub.SubscriberCount);
    }

    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    [InlineData("")]
    public void Publish_InvalidIdentifier_Throws(string id)
    {
        SseEventHub hub = NewHub();

        Assert.ThrowsAny<ArgumentException>(() => hub.Publish(new SseEvent(id, "changed", "{}")));
    }

    private static SseEventHub NewHub(int replayCapacity = 16, int subscriberBufferCapacity = 16) =>
        new(new SseEventHubOptions { ReplayCapacity = replayCapacity, SubscriberBufferCapacity = subscriberBufferCapacity });

    private static Func<SseEvent, bool> ForAudience(string audience) =>
        sseEvent => sseEvent.Audience is null || sseEvent.Audience == audience;

    private static Task<List<SseItem<string>>> ReadAsync(SseEventHub hub, string? lastEventId, int count) =>
        TakeAsync(hub.StreamAsync(lastEventId, cancellationToken: TestContext.Current.CancellationToken), count);

    private static async Task<List<SseItem<string>>> TakeAsync(IAsyncEnumerable<SseItem<string>> items, int count)
    {
        // A stream that should end, or an event that never comes, fails the test in seconds instead of hanging it.
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        List<SseItem<string>> taken = [];
        await foreach (SseItem<string> item in items.WithCancellation(timeout.Token))
        {
            taken.Add(item);
            if (taken.Count == count)
            {
                break;
            }
        }

        return taken;
    }
}
