using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace MyApp.ServerSentEvents;

/// <summary>
/// Applies the connection rules of <see cref="SseStreamOptions"/> to any stream of response items: an immediate first event,
/// heartbeats while the stream is silent, a maximum lifetime and a clean end when the application stops.
/// </summary>
/// <remarks>
/// <para>
/// <c>TypedResults.ServerSentEvents</c> sends the response headers with the first event. The first event written here sends
/// them at once, so clients, proxies and the attempt timeouts of resilience handlers see the connection open, and it carries
/// the <c>retry</c> field with a random spread.
/// </para>
/// <para>
/// When the lifetime ends or the application stops, the stream completes normally instead of failing: the client reconnects
/// with its last event identifier. Without this, an open stream delays the shutdown of the host until its shutdown timeout
/// (30 seconds by default) and is then aborted.
/// </para>
/// </remarks>
/// <param name="options">The connection options.</param>
/// <param name="timeProvider">The clock for heartbeats and the lifetime.</param>
/// <param name="lifetime">The host lifetime, whose stopping token ends every stream.</param>
public sealed class SseConnectionPolicy(IOptions<SseStreamOptions> options, TimeProvider timeProvider, IHostApplicationLifetime lifetime)
{
    private readonly SseStreamOptions _options = options.Value;

    /// <summary>
    /// Wraps a stream of items with the connection rules.
    /// </summary>
    /// <typeparam name="T">The type of the item data.</typeparam>
    /// <param name="source">The items of the stream; it must observe the cancellation token it is enumerated with.</param>
    /// <param name="cancellationToken">
    /// The request token; <c>TypedResults.ServerSentEvents</c> passes <c>HttpContext.RequestAborted</c> when it enumerates.
    /// </param>
    /// <returns>The items to write to the response, including heartbeats.</returns>
    public async IAsyncEnumerable<SseItem<T>> Apply<T>(
        IAsyncEnumerable<SseItem<T>> source,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using CancellationTokenSource maxLifetime = new(_options.MaxConnectionLifetime, timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, lifetime.ApplicationStopping, maxLifetime.Token);

        yield return Heartbeat<T>() with { ReconnectionInterval = NextReconnectionInterval() };

        IAsyncEnumerator<SseItem<T>> enumerator = source.GetAsyncEnumerator(linked.Token);
        Task<bool>? pending = null;
        try
        {
            while (true)
            {
                pending ??= enumerator.MoveNextAsync().AsTask();
                bool timedOut = false;
                bool hasItem = false;
                try
                {
                    hasItem = await pending.WaitAsync(_options.HeartbeatInterval, timeProvider, linked.Token).ConfigureAwait(false);
                    pending = null;
                }
                catch (TimeoutException)
                {
                    // Silent for a whole interval: the pending read stays and a heartbeat keeps the connection alive.
                    timedOut = true;
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    // Disconnection, lifetime or shutdown: end the stream normally.
                    yield break;
                }

                if (!timedOut && !hasItem)
                {
                    yield break;
                }

                yield return timedOut ? Heartbeat<T>() : enumerator.Current;
            }
        }
        finally
        {
            if (pending is not null)
            {
                await linked.CancelAsync().ConfigureAwait(false);
                try
                {
                    await pending.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // The source observed the cancellation, as required.
                }
            }

            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }

    private SseItem<T> Heartbeat<T>()
    {
        // Empty data: browsers dispatch the heartbeat only to listeners of its type, never to onmessage.
        T data = typeof(T) == typeof(string) ? (T)(object)string.Empty : default!;
        return new SseItem<T>(data, _options.HeartbeatEventType);
    }

    // Jitter needs spread, not unpredictability; RandomNumberGenerator keeps security scanners from flagging Random.
    private TimeSpan NextReconnectionInterval() =>
        _options.ReconnectionDelay + (_options.ReconnectionJitter * (RandomNumberGenerator.GetInt32(0, 1001) / 1000.0));
}
