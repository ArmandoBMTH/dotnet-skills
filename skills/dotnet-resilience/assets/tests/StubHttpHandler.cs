using System.Collections.Concurrent;
using System.Diagnostics;

namespace MyApp.Resilience.Tests;

/// <summary>
/// One request as the dependency received it.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path and query.</param>
/// <param name="IdempotencyKey">The <c>Idempotency-Key</c> header, if any.</param>
/// <param name="Body">The body, read as text.</param>
/// <param name="ReceivedAt">When it arrived, on a monotonic clock.</param>
public sealed record ReceivedRequest(HttpMethod Method, string Path, string? IdempotencyKey, string? Body, TimeSpan ReceivedAt);

/// <summary>
/// Stands in for a dependency at the bottom of the client pipeline: records every attempt and answers with a scripted
/// behavior, so retries, timeouts and the circuit breaker run for real.
/// </summary>
/// <param name="respond">Produces the response for the attempt with the given 1-based number.</param>
public sealed class StubHttpHandler(Func<int, HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly ConcurrentQueue<ReceivedRequest> _received = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _attempts;

    /// <summary>
    /// Gets the requests received so far, in order.
    /// </summary>
    public IReadOnlyList<ReceivedRequest> Received => [.. _received];

    /// <summary>
    /// Answers every attempt with the given status codes in order, repeating the last one.
    /// </summary>
    /// <param name="statuses">The status codes.</param>
    /// <returns>The handler.</returns>
    public static StubHttpHandler Sequence(params int[] statuses) =>
        new((attempt, _, _) => Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)statuses[Math.Min(attempt, statuses.Length) - 1])));

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        int attempt = Interlocked.Increment(ref _attempts);
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        string? key = request.Headers.TryGetValues("Idempotency-Key", out IEnumerable<string>? values) ? values.Single() : null;
        _received.Enqueue(new ReceivedRequest(request.Method, request.RequestUri!.PathAndQuery, key, body, _clock.Elapsed));

        HttpResponseMessage response = await respond(attempt, request, cancellationToken);
        response.RequestMessage = request;
        return response;
    }
}
