using System.Net;
using System.Net.Http.Headers;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;

namespace MyApp.ServerSentEvents.Client;

/// <summary>
/// Reads a server-sent event stream from .NET with the behavior of a browser <c>EventSource</c>: it reconnects with
/// <c>Last-Event-ID</c>, honors <c>retry</c>, stops on 204, and adds what a server-side client needs: a bounded event size,
/// an idle timeout and exponential backoff after failures.
/// </summary>
/// <remarks>
/// <para>
/// The request uses <see cref="HttpCompletionOption.ResponseHeadersRead"/>: without it <see cref="HttpClient"/> buffers the
/// whole body, which for an endless stream never completes and grows memory. <see cref="HttpClient.Timeout"/> and the
/// timeouts of a resilience handler apply only until the response headers arrive.
/// </para>
/// <para>
/// Failures to connect, 408, 429 and 5xx responses, dropped connections and idle streams are retried with backoff (and
/// <c>Retry-After</c> when present); any other status ends the enumeration with <see cref="HttpRequestException"/>, as does a
/// 200 response that is not <c>text/event-stream</c>. Cancel the token to stop reading.
/// </para>
/// </remarks>
/// <param name="httpClient">The client, from <c>IHttpClientFactory</c>.</param>
/// <param name="options">The limits and reconnection settings.</param>
/// <param name="timeProvider">The clock for delays and the idle timeout.</param>
/// <param name="logger">The logger.</param>
public sealed partial class SseClient(HttpClient httpClient, SseClientOptions options, TimeProvider timeProvider, ILogger<SseClient> logger)
{
    private const string LastEventIdHeaderName = "Last-Event-ID";
    private const string EventStreamMediaType = "text/event-stream";
    private const string ProblemMediaType = "application/problem+json";

    /// <summary>
    /// Reads the events of a stream, reconnecting as needed, until the server answers 204, a non-retryable error occurs or
    /// the token is canceled.
    /// </summary>
    /// <param name="requestUri">The stream address.</param>
    /// <param name="lastEventId">The position to resume from, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The events, without the ignored types such as heartbeats.</returns>
    public async IAsyncEnumerable<SseItem<string>> ReadAsync(
        Uri requestUri,
        string? lastEventId = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestUri);
        // Logged without the query string, which may carry identifiers.
        string endpoint = requestUri.IsAbsoluteUri ? requestUri.GetLeftPart(UriPartial.Path) : requestUri.OriginalString.Split('?', 2)[0];
        TimeSpan reconnectionDelay = options.ReconnectionDelay;
        int consecutiveFailures = 0;

        while (true)
        {
            ConnectResult connection = await ConnectAsync(requestUri, lastEventId, endpoint, cancellationToken).ConfigureAwait(false);
            if (connection.Stop)
            {
                yield break;
            }

            bool failed = connection.Response is null;
            if (connection.Response is HttpResponseMessage response)
            {
                using (response)
                {
                    Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    await using EventSizeGuardStream guarded = new(body, options.MaxEventBytes);
                    using CancellationTokenSource idle = new(Timeout.InfiniteTimeSpan, timeProvider);
                    using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, idle.Token);
                    SseParser<string> parser = SseParser.Create(guarded);
                    IAsyncEnumerator<SseItem<string>> events = parser.EnumerateAsync(linked.Token).GetAsyncEnumerator(linked.Token);
                    try
                    {
                        while (true)
                        {
                            idle.CancelAfter(options.IdleTimeout);
                            bool moved;
                            try
                            {
                                moved = await events.MoveNextAsync().ConfigureAwait(false);
                            }
                            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                            {
                                LogIdle(logger, endpoint, options.IdleTimeout);
                                failed = true;
                                break;
                            }
                            catch (Exception exception) when (exception is IOException or HttpRequestException && !cancellationToken.IsCancellationRequested)
                            {
                                LogDropped(logger, endpoint, exception);
                                failed = true;
                                break;
                            }

                            if (!moved)
                            {
                                break;
                            }

                            consecutiveFailures = 0;
                            lastEventId = parser.LastEventId.Length == 0 ? null : parser.LastEventId;
                            SseItem<string> item = events.Current;
                            if (item.ReconnectionInterval is TimeSpan retry)
                            {
                                reconnectionDelay = retry;
                            }

                            if (!options.IgnoredEventTypes.Contains(item.EventType))
                            {
                                // The caller's processing time is not silence on the connection: pause the idle timer.
                                idle.CancelAfter(Timeout.InfiniteTimeSpan);
                                yield return item;
                            }
                        }
                    }
                    finally
                    {
                        await events.DisposeAsync().ConfigureAwait(false);
                    }
                }
            }

            TimeSpan delay = reconnectionDelay;
            if (failed)
            {
                consecutiveFailures++;
                double backoff = Math.Pow(2, Math.Min(consecutiveFailures - 1, 16));
                delay = TimeSpan.FromMilliseconds(Math.Min(options.MaxReconnectionDelay.TotalMilliseconds, reconnectionDelay.TotalMilliseconds * backoff));
            }

            if (connection.RetryAfter is TimeSpan retryAfter && retryAfter > delay)
            {
                delay = retryAfter;
            }

            LogReconnecting(logger, endpoint, delay.TotalMilliseconds);
            await Task.Delay(delay, timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ConnectResult> ConnectAsync(Uri requestUri, string? lastEventId, string endpoint, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(EventStreamMediaType));

        // Errors before the stream (400, 401, 429) then arrive as Problem Details; browsers accept only the stream type.
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(ProblemMediaType, 0.9));
        if (lastEventId is not null)
        {
            request.Headers.TryAddWithoutValidation(LastEventIdHeaderName, lastEventId);
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Network failure, or HttpClient.Timeout before the headers arrived.
            LogConnectFailed(logger, endpoint, exception);
            return new ConnectResult(null, null, Stop: false);
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.OK when string.Equals(response.Content.Headers.ContentType?.MediaType, EventStreamMediaType, StringComparison.OrdinalIgnoreCase):
                return new ConnectResult(response, null, Stop: false);
            case HttpStatusCode.OK:
                response.Dispose();
                throw new HttpRequestException(HttpRequestError.InvalidResponse, "The response is not an event stream.", null, HttpStatusCode.OK);
            case HttpStatusCode.NoContent:
                // The server asks the client to stop reconnecting.
                response.Dispose();
                return new ConnectResult(null, null, Stop: true);
            case HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError
                or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout:
                TimeSpan? retryAfter = RetryAfterOf(response);
                LogTransientStatus(logger, endpoint, (int)response.StatusCode);
                response.Dispose();
                return new ConnectResult(null, retryAfter, Stop: false);
            default:
                HttpStatusCode status = response.StatusCode;
                response.Dispose();
                throw new HttpRequestException(HttpRequestError.Unknown, $"The event stream request failed with status code {(int)status}.", null, status);
        }
    }

    private TimeSpan? RetryAfterOf(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: TimeSpan delta } => delta,
        { Date: DateTimeOffset date } => date - timeProvider.GetUtcNow(),
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Event stream {Endpoint} was silent for {IdleTimeout}; reconnecting.")]
    private static partial void LogIdle(ILogger logger, string endpoint, TimeSpan idleTimeout);

    [LoggerMessage(Level = LogLevel.Information, Message = "Event stream {Endpoint} was interrupted.")]
    private static partial void LogDropped(ILogger logger, string endpoint, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event stream {Endpoint} could not be opened.")]
    private static partial void LogConnectFailed(ILogger logger, string endpoint, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event stream {Endpoint} answered {StatusCode}; retrying.")]
    private static partial void LogTransientStatus(ILogger logger, string endpoint, int statusCode);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Reconnecting to event stream {Endpoint} in {DelayMilliseconds} ms.")]
    private static partial void LogReconnecting(ILogger logger, string endpoint, double delayMilliseconds);

    private readonly record struct ConnectResult(HttpResponseMessage? Response, TimeSpan? RetryAfter, bool Stop);
}
