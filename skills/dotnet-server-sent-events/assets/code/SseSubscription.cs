using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace MyApp.ServerSentEvents;

/// <summary>
/// One subscriber of an <see cref="SseEventHub"/>: the events to replay and a bounded buffer of live events.
/// </summary>
public sealed class SseSubscription : IDisposable
{
    private readonly SseEventHub _hub;
    private readonly Func<SseEvent, bool>? _filter;
    private readonly Channel<SseEvent> _channel;
    private readonly List<SseEvent> _initial;
    private readonly Func<string, string, bool>? _isAfter;
    private string? _skipThrough;
    private int _disposed;

    internal SseSubscription(
        SseEventHub hub,
        Func<SseEvent, bool>? filter,
        int capacity,
        List<SseEvent> initial,
        string? skipThrough,
        Func<string, string, bool>? isAfter)
    {
        _hub = hub;
        _filter = filter;
        _initial = initial;
        _skipThrough = skipThrough;
        _isAfter = isAfter;

        // Wait mode makes TryWrite return false when the buffer is full, instead of silently dropping an event.
        _channel = Channel.CreateBounded<SseEvent>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    /// <summary>
    /// Returns the replayed or control events, then the live events, as response items.
    /// </summary>
    /// <param name="cancellationToken">Ends the enumeration.</param>
    /// <returns>The items to write to the response.</returns>
    public async IAsyncEnumerable<SseItem<string>> ReadAllAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (SseEvent sseEvent in _initial)
        {
            yield return sseEvent.ToSseItem();
        }

        _initial.Clear();
        await foreach (SseEvent sseEvent in _channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            if (_skipThrough is not null)
            {
                // The client already has every event up to its position, received from a faster instance.
                if (!_isAfter!(sseEvent.Id, _skipThrough))
                {
                    continue;
                }

                _skipThrough = null;
            }

            yield return sseEvent.ToSseItem();
        }
    }

    /// <summary>
    /// Removes the subscriber from the hub and ends its stream.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _hub.Remove(this);
            _channel.Writer.TryComplete();
        }
    }

    internal bool Accepts(SseEvent sseEvent) => _filter is null || _filter(sseEvent);

    internal bool TryDeliver(SseEvent sseEvent) => _channel.Writer.TryWrite(sseEvent);

    internal void Complete() => _channel.Writer.TryComplete();
}
