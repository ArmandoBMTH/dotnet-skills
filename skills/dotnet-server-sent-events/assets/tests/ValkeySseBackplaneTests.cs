using System.Diagnostics;
using System.Net.ServerSentEvents;
using Microsoft.Extensions.Logging.Abstractions;
using MyApp.ServerSentEvents.Valkey;
using StackExchange.Redis;

namespace MyApp.ServerSentEvents.Tests;

public sealed class ValkeySseBackplaneTests(ValkeyContainerFixture valkey) : IClassFixture<ValkeyContainerFixture>, IAsyncDisposable
{
    private readonly string _prefix = $"tests-{Guid.NewGuid():N}";
    private readonly List<ValkeySseBackplane> _started = [];

    [Fact]
    public async Task PublishAsync_OnOneInstance_ReachesEveryInstanceWithTheSameIdentifier()
    {
        (SseEventHub hubA, ValkeySseBackplane backplaneA) = await StartInstanceAsync();
        (SseEventHub hubB, _) = await StartInstanceAsync();

        string id = await backplaneA.PublishAsync("changed", "{}", cancellationToken: TestContext.Current.CancellationToken);

        await WaitUntilAsync(() => hubA.LastEventId == id && hubB.LastEventId == id);

        Assert.Equal((id, id), (hubA.LastEventId, hubB.LastEventId));
    }

    [Fact]
    public async Task Reconnect_ToAnotherInstance_ReplaysFromTheSharedIdentifier()
    {
        (_, ValkeySseBackplane backplaneA) = await StartInstanceAsync();
        (SseEventHub hubB, _) = await StartInstanceAsync();
        string seenOnA = await backplaneA.PublishAsync("changed", "1", cancellationToken: TestContext.Current.CancellationToken);
        string missed = await backplaneA.PublishAsync("changed", "2", cancellationToken: TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => hubB.LastEventId == missed);

        await using IAsyncEnumerator<SseItem<string>> replay = hubB.StreamAsync(seenOnA, cancellationToken: TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);

        Assert.True(await replay.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal((missed, "2"), (replay.Current.EventId, replay.Current.Data));
    }

    [Fact]
    public async Task Start_WithExistingEntries_BackfillsTheHub()
    {
        (_, ValkeySseBackplane publisher) = await StartInstanceAsync();
        string first = await publisher.PublishAsync("changed", "1", cancellationToken: TestContext.Current.CancellationToken);
        await publisher.PublishAsync("changed", "2", cancellationToken: TestContext.Current.CancellationToken);
        string last = await publisher.PublishAsync("changed", "3", cancellationToken: TestContext.Current.CancellationToken);

        (SseEventHub lateHub, _) = await StartInstanceAsync();

        await WaitUntilAsync(() => lateHub.LastEventId == last);
        using SseSubscription subscription = lateHub.Subscribe(first);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        List<string> replayed = [];
        await foreach (SseItem<string> item in subscription.ReadAllAsync(timeout.Token))
        {
            replayed.Add(item.Data);
            if (replayed.Count == 2)
            {
                break;
            }
        }

        Assert.Equal(["2", "3"], replayed);
    }

    [Fact]
    public async Task Read_EntriesTrimmedBeforeThisInstanceReadThem_InvalidatesTheHub()
    {
        (SseEventHub hub, ValkeySseBackplane backplane) = await StartInstanceAsync(pollInterval: TimeSpan.FromMinutes(5));
        string seen = await backplane.PublishAsync("changed", "1", cancellationToken: TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => hub.LastEventId == seen);
        using SseSubscription connected = hub.Subscribe(seen);

        // Entries appended without a notification, then trimmed, so this instance never reads them.
        IDatabase database = valkey.Connection.GetDatabase();
        await database.StreamAddAsync(StreamKey, [new NameValueEntry("t", "changed"), new NameValueEntry("d", "2"), new NameValueEntry("a", "")]);
        await database.StreamAddAsync(StreamKey, [new NameValueEntry("t", "changed"), new NameValueEntry("d", "3"), new NameValueEntry("a", "")]);
        await database.StreamTrimAsync(StreamKey, 1, useApproximateMaxLength: false);
        string last = await backplane.PublishAsync("changed", "4", cancellationToken: TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => hub.LastEventId == last);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await foreach (SseItem<string> item in connected.ReadAllAsync(timeout.Token))
        {
            Assert.Fail($"The disconnected subscriber received {item.Data}.");
        }

        Assert.Equal("reset", (await hub.StreamAsync(seen, cancellationToken: timeout.Token).FirstAsync(timeout.Token)).EventType);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (ValkeySseBackplane backplane in _started)
        {
            await backplane.StopAsync(CancellationToken.None);
            backplane.Dispose();
        }
    }

    private string StreamKey => $"{_prefix}:sse:orders";

    private async Task<(SseEventHub Hub, ValkeySseBackplane Backplane)> StartInstanceAsync(TimeSpan? pollInterval = null)
    {
        SseEventHub hub = new(new SseEventHubOptions { IsAfter = ValkeyStreamId.IsAfter });
        ValkeySseBackplane backplane = new(
            valkey.Connection,
            hub,
            new ValkeySseBackplaneOptions
            {
                StreamKey = StreamKey,
                NotificationChannel = $"{_prefix}:sse:orders:notify",
                PollInterval = pollInterval ?? TimeSpan.FromMilliseconds(200),
            },
            TimeProvider.System,
            NullLogger<ValkeySseBackplane>.Instance);
        await backplane.StartAsync(TestContext.Current.CancellationToken);
        _started.Add(backplane);
        return (hub, backplane);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        long start = Stopwatch.GetTimestamp();
        while (!condition())
        {
            Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(5), "The instances did not converge in time.");

            // audit-tests: ignore TS004 (polling interval).
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }
}
