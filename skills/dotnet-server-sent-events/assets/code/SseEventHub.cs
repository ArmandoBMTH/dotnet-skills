using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace MyApp.ServerSentEvents;

/// <summary>
/// Fans out the events of one stream to its subscribers in this process, with a bounded replay window for reconnections
/// and a bounded buffer per subscriber.
/// </summary>
/// <remarks>
/// <para>
/// Each event is serialized once by the publisher and the same instance is shared by every subscriber. Memory is bounded by
/// <see cref="SseEventHubOptions.ReplayCapacity"/> events plus <see cref="SseEventHubOptions.SubscriberBufferCapacity"/>
/// events per subscriber: a subscriber that cannot keep up is disconnected, never allowed to grow memory, and replays what it
/// missed when it reconnects.
/// </para>
/// <para>
/// Publishing, subscribing and replaying run under one lock, so a new subscriber never misses or duplicates an event that is
/// published while it subscribes. Delivery to a subscriber is a non-blocking write to its buffer, so a publisher never waits
/// for a slow client. Filters run under that lock: keep them cheap, free of I/O and exceptions.
/// </para>
/// <para>
/// Identifiers start with a random prefix per process, so a position from before a restart, or from another instance, is
/// never confused with a current one: it produces the reset event. Across several instances, publish through
/// <c>ValkeySseBackplane</c>, which assigns identifiers shared by every instance.
/// </para>
/// </remarks>
public sealed class SseEventHub
{
    private readonly Lock _gate = new();
    private readonly SseEventHubOptions _options;
    private readonly SseEvent[] _replay;
    private readonly HashSet<SseSubscription> _subscribers = [];
    private readonly string _idPrefix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
    private int _replayStart;
    private int _replayCount;
    private long _sequence;
    private long _overflowCount;
    private string _lastEventId;

    // The position just before the oldest event of the window: a client there has missed nothing the window holds.
    // Null when it is unknown (after a preload or an invalidation).
    private string? _windowStartId;

    /// <summary>
    /// Initializes a new instance of the <see cref="SseEventHub"/> class.
    /// </summary>
    /// <param name="options">The memory bounds and control event types.</param>
    public SseEventHub(SseEventHubOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.ReplayCapacity, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.SubscriberBufferCapacity, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ReadyEventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ResetEventType);
        _options = options;
        _replay = new SseEvent[options.ReplayCapacity];
        _lastEventId = InitialPosition();
        _windowStartId = _lastEventId;
    }

    /// <summary>
    /// Gets the identifier of the last published event: the current position of the stream. Return it with a snapshot so
    /// the client can open the stream from that position without a gap.
    /// </summary>
    public string LastEventId
    {
        get
        {
            lock (_gate)
            {
                return _lastEventId;
            }
        }
    }

    /// <summary>
    /// Gets the number of connected subscribers.
    /// </summary>
    public int SubscriberCount
    {
        get
        {
            lock (_gate)
            {
                return _subscribers.Count;
            }
        }
    }

    /// <summary>
    /// Gets how many subscribers were disconnected because their buffer was full.
    /// </summary>
    public long OverflowCount => Interlocked.Read(ref _overflowCount);

    /// <summary>
    /// Publishes an event with an identifier assigned by this hub.
    /// </summary>
    /// <param name="type">The event type; no line breaks.</param>
    /// <param name="data">The serialized payload; serialize it once, before calling.</param>
    /// <param name="audience">The audience key, or <see langword="null"/> for every subscriber.</param>
    /// <returns>The published event.</returns>
    public SseEvent Publish(string type, string data, string? audience = null)
    {
        ValidateField(type, nameof(type));
        ArgumentNullException.ThrowIfNull(data);
        lock (_gate)
        {
            SseEvent sseEvent = new($"{_idPrefix}-{++_sequence}", type, data, audience);
            AppendLocked(sseEvent);
            DeliverLocked(sseEvent);
            return sseEvent;
        }
    }

    /// <summary>
    /// Publishes an event whose identifier was assigned elsewhere, such as a shared stream on Valkey. The caller publishes
    /// in identifier order and never reuses an identifier.
    /// </summary>
    /// <param name="sseEvent">The event to publish.</param>
    public void Publish(SseEvent sseEvent)
    {
        Validate(sseEvent);
        lock (_gate)
        {
            AppendLocked(sseEvent);
            DeliverLocked(sseEvent);
        }
    }

    /// <summary>
    /// Adds past events to the replay window without delivering them to connected subscribers, for example the recent
    /// entries of a shared stream when an instance starts. Positions issued before the preload then produce the reset event.
    /// </summary>
    /// <param name="events">The events, oldest first.</param>
    public void Preload(IEnumerable<SseEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        lock (_gate)
        {
            foreach (SseEvent sseEvent in events)
            {
                Validate(sseEvent);
                AppendLocked(sseEvent);
            }

            _windowStartId = null;
        }
    }

    /// <summary>
    /// Discards the replay window and disconnects every subscriber, for example after events were lost upstream. Every
    /// client then reconnects and receives the reset event, so it reloads its state instead of showing a gap.
    /// </summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            Array.Clear(_replay);
            _replayStart = 0;
            _replayCount = 0;
            _lastEventId = InitialPosition();
            _windowStartId = null;
            foreach (SseSubscription subscription in _subscribers)
            {
                subscription.Complete();
            }

            _subscribers.Clear();
        }
    }

    /// <summary>
    /// Subscribes to the stream and returns its events as the items of a response: first the ready event, the replayed
    /// events or the reset event, then the live events until the subscriber is canceled or disconnected for being slow.
    /// </summary>
    /// <remarks>
    /// The subscription starts when the response starts enumerating and ends when the enumeration ends, so pass the result
    /// to <c>TypedResults.ServerSentEvents</c> directly or through <c>SseConnectionPolicy.Apply</c>.
    /// </remarks>
    /// <param name="lastEventId">The validated position of the client, or <see langword="null"/> for a new client.</param>
    /// <param name="filter">Selects the events this subscriber may receive (for example by audience), or <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">Ends the subscription.</param>
    /// <returns>The items to write to the response.</returns>
    public async IAsyncEnumerable<SseItem<string>> StreamAsync(
        string? lastEventId,
        Func<SseEvent, bool>? filter = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using SseSubscription subscription = Subscribe(lastEventId, filter);
        await foreach (SseItem<string> item in subscription.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    /// <summary>
    /// Subscribes to the stream. Prefer <see cref="StreamAsync"/>, which also disposes the subscription.
    /// </summary>
    /// <param name="lastEventId">The validated position of the client, or <see langword="null"/> for a new client.</param>
    /// <param name="filter">Selects the events this subscriber may receive, or <see langword="null"/> for all.</param>
    /// <returns>The subscription; dispose it when the client disconnects.</returns>
    public SseSubscription Subscribe(string? lastEventId, Func<SseEvent, bool>? filter = null)
    {
        lock (_gate)
        {
            List<SseEvent> initial = [];
            string? skipThrough = null;
            if (string.IsNullOrEmpty(lastEventId))
            {
                // The identifier gives a new client a position, so a reconnection before its first event loses nothing.
                initial.Add(new SseEvent(_lastEventId, _options.ReadyEventType, string.Empty));
            }
            else if (!string.Equals(lastEventId, _lastEventId, StringComparison.Ordinal))
            {
                bool atWindowStart = string.Equals(lastEventId, _windowStartId, StringComparison.Ordinal);
                int position = atWindowStart ? -1 : IndexOfLocked(lastEventId);
                if (atWindowStart || position >= 0)
                {
                    for (int index = position + 1; index < _replayCount; index++)
                    {
                        SseEvent replayed = At(index);
                        if (filter is null || filter(replayed))
                        {
                            initial.Add(replayed);
                        }
                    }
                }
                else if (_options.IsAfter?.Invoke(lastEventId, _lastEventId) is true)
                {
                    // Issued by an instance that has read further: skip live events up to that position instead of resetting.
                    skipThrough = lastEventId;
                }
                else
                {
                    initial.Add(new SseEvent(_lastEventId, _options.ResetEventType, string.Empty));
                }
            }

            SseSubscription subscription = new(this, filter, _options.SubscriberBufferCapacity, initial, skipThrough, _options.IsAfter);
            _subscribers.Add(subscription);
            return subscription;
        }
    }

    internal void Remove(SseSubscription subscription)
    {
        lock (_gate)
        {
            _subscribers.Remove(subscription);
        }
    }

    private static void Validate(SseEvent sseEvent)
    {
        ArgumentNullException.ThrowIfNull(sseEvent);
        ValidateField(sseEvent.Id, nameof(sseEvent));
        ValidateField(sseEvent.Type, nameof(sseEvent));
        ArgumentNullException.ThrowIfNull(sseEvent.Data, nameof(sseEvent));
    }

    private static void ValidateField(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
        if (value.AsSpan().ContainsAny('\r', '\n', '\0'))
        {
            throw new ArgumentException("Event identifiers and types cannot contain line breaks or NUL characters.", parameterName);
        }
    }

    private string InitialPosition() => $"{_idPrefix}-0";

    private void AppendLocked(SseEvent sseEvent)
    {
        if (_replayCount == _replay.Length)
        {
            // The evicted event becomes the position just before the window.
            _windowStartId = _replay[_replayStart].Id;
            _replay[_replayStart] = sseEvent;
            _replayStart = (_replayStart + 1) % _replay.Length;
        }
        else
        {
            _replay[(_replayStart + _replayCount) % _replay.Length] = sseEvent;
            _replayCount++;
        }

        _lastEventId = sseEvent.Id;
    }

    private void DeliverLocked(SseEvent sseEvent)
    {
        List<SseSubscription>? overflowed = null;
        foreach (SseSubscription subscription in _subscribers)
        {
            if (subscription.Accepts(sseEvent) && !subscription.TryDeliver(sseEvent))
            {
                (overflowed ??= []).Add(subscription);
            }
        }

        if (overflowed is not null)
        {
            foreach (SseSubscription subscription in overflowed)
            {
                // The subscriber reads what is buffered, its stream ends, and the client reconnects with its position.
                _subscribers.Remove(subscription);
                subscription.Complete();
                Interlocked.Increment(ref _overflowCount);
            }
        }
    }

    private SseEvent At(int index) => _replay[(_replayStart + index) % _replay.Length];

    private int IndexOfLocked(string eventId)
    {
        // Reconnecting clients are usually close to the end, so search from the newest event.
        for (int index = _replayCount - 1; index >= 0; index--)
        {
            if (string.Equals(At(index).Id, eventId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }
}
