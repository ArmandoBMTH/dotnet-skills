using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MyApp.ServerSentEvents.Tests;

public sealed class SseConnectionPolicyTests : IDisposable
{
    private static readonly SseStreamOptions s_options = new()
    {
        HeartbeatInterval = TimeSpan.FromSeconds(15),
        MaxConnectionLifetime = TimeSpan.FromMinutes(30),
        ReconnectionDelay = TimeSpan.FromSeconds(3),
        ReconnectionJitter = TimeSpan.FromSeconds(5),
    };

    private readonly FakeTimeProvider _clock = new();
    private readonly TestLifetime _lifetime = new();
    // audit-sse: ignore SSE002 (the source written by the test itself).
    private readonly Channel<SseItem<string>> _source = Channel.CreateUnbounded<SseItem<string>>();

    [Fact]
    public async Task Apply_FirstItem_IsAHeartbeatWithASpreadReconnectionInterval()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();

        Assert.True(await WithinAsync(stream.MoveNextAsync()));

        Assert.Equal("heartbeat", stream.Current.EventType);
        Assert.Equal(string.Empty, stream.Current.Data);
        Assert.InRange(stream.Current.ReconnectionInterval!.Value, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task Apply_SourceItems_PassThroughUnchanged()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();
        await stream.MoveNextAsync();
        _source.Writer.TryWrite(new SseItem<string>("{}", "changed") { EventId = "1" });

        Assert.True(await WithinAsync(stream.MoveNextAsync()));

        Assert.Equal(("changed", "1"), (stream.Current.EventType, stream.Current.EventId));
    }

    [Fact]
    public async Task Apply_SilentSource_SendsAHeartbeatAfterTheInterval()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();
        await stream.MoveNextAsync();

        ValueTask<bool> next = stream.MoveNextAsync();
        Assert.False(next.IsCompleted);
        _clock.Advance(TimeSpan.FromSeconds(15));

        Assert.True(await WithinAsync(next));
        Assert.Equal("heartbeat", stream.Current.EventType);
        Assert.Null(stream.Current.ReconnectionInterval);
    }

    [Fact]
    public async Task Apply_HeartbeatWhileWaiting_KeepsTheEventThatArrivesLater()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();
        await stream.MoveNextAsync();
        ValueTask<bool> heartbeat = stream.MoveNextAsync();
        _clock.Advance(TimeSpan.FromSeconds(15));
        await heartbeat;

        _source.Writer.TryWrite(new SseItem<string>("{}", "changed"));

        Assert.True(await WithinAsync(stream.MoveNextAsync()));
        Assert.Equal("changed", stream.Current.EventType);
    }

    [Fact]
    public async Task Apply_LifetimeElapsed_EndsTheStreamNormally()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();
        await stream.MoveNextAsync();

        ValueTask<bool> heartbeat = stream.MoveNextAsync();

        // The heartbeat timer fires first, then the lifetime ends.
        _clock.Advance(TimeSpan.FromMinutes(30));

        Assert.True(await WithinAsync(heartbeat));
        Assert.False(await WithinAsync(stream.MoveNextAsync()));
    }

    [Fact]
    public async Task Apply_ApplicationStopping_EndsTheStreamNormally()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();
        await stream.MoveNextAsync();
        ValueTask<bool> next = stream.MoveNextAsync();

        _lifetime.Stop();

        Assert.False(await WithinAsync(next));
    }

    [Fact]
    public async Task Apply_SourceCompletes_EndsTheStream()
    {
        await using IAsyncEnumerator<SseItem<string>> stream = Start();
        await stream.MoveNextAsync();

        _source.Writer.Complete();

        Assert.False(await WithinAsync(stream.MoveNextAsync()));
    }

    public void Dispose() => _lifetime.Dispose();

    // A stream that should end, or an item that never comes, fails the test in seconds instead of hanging it.
    private static Task<bool> WithinAsync(ValueTask<bool> pending) =>
        pending.AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    private IAsyncEnumerator<SseItem<string>> Start()
    {
        SseConnectionPolicy policy = new(Options.Create(s_options), _clock, _lifetime);
        return policy.Apply(ReadSource()).GetAsyncEnumerator(TestContext.Current.CancellationToken);
    }

    private async IAsyncEnumerable<SseItem<string>> ReadSource([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (SseItem<string> item in _source.Reader.ReadAllAsync(cancellationToken))
        {
            yield return item;
        }
    }

    private sealed class TestLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => _stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();

        public void Stop() => _stopping.Cancel();

        public void Dispose() => _stopping.Dispose();
    }
}
