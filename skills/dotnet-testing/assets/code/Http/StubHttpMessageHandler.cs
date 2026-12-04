using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace MyApp.Testing.Http;

/// <summary>
/// Replaces the network for outbound <see cref="HttpClient"/> calls to services the test does not run
/// (third-party APIs, other teams' services): answers from configured routes and records every request.
/// </summary>
/// <remarks>
/// A request without a matching route throws, so a test never reaches a real service by accident.
/// Routes match the method and the path (query excluded); a path ending in <c>*</c> matches by prefix.
/// The last matching route wins, so a test can override a default route.
/// </remarks>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();
    private readonly Lock _gate = new();
    private readonly List<Route> _routes = [];

    /// <summary>Gets the requests received, in order.</summary>
    public IReadOnlyCollection<RecordedRequest> Requests => [.. _requests];

    /// <summary>Answers matching requests with the response the function builds.</summary>
    /// <param name="method">HTTP method to match.</param>
    /// <param name="path">Absolute path to match, such as <c>/rooms/42</c>, or a prefix ending in <c>*</c>.</param>
    /// <param name="respond">Builds a new response for each request.</param>
    /// <returns>This handler, for chaining.</returns>
    public StubHttpMessageHandler On(HttpMethod method, string path, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(respond);
        lock (_gate)
        {
            _routes.Add(new Route(method, path, respond));
        }

        return this;
    }

    /// <summary>Answers matching requests with a status code and an optional JSON body.</summary>
    /// <param name="method">HTTP method to match.</param>
    /// <param name="path">Absolute path to match, or a prefix ending in <c>*</c>.</param>
    /// <param name="status">Status code of the response.</param>
    /// <param name="jsonBody">Object serialized as the JSON body, or <see langword="null"/> for an empty body.</param>
    /// <returns>This handler, for chaining.</returns>
    public StubHttpMessageHandler On(HttpMethod method, string path, HttpStatusCode status, object? jsonBody = null) =>
        On(method, path, _ => new HttpResponseMessage(status)
        {
            Content = jsonBody is null ? null : JsonContent.Create(jsonBody, jsonBody.GetType()),
        });

    /// <summary>Removes every route and recorded request, so the next test starts clean.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _routes.Clear();
        }

        _requests.Clear();
    }

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Uri uri = request.RequestUri ?? throw new InvalidOperationException("The request has no URI.");
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Enqueue(new RecordedRequest(request.Method, uri, body));

        Route? route;
        lock (_gate)
        {
            route = _routes.LastOrDefault(candidate => candidate.Matches(request.Method, uri.AbsolutePath));
        }

        if (route is null)
        {
            throw new InvalidOperationException($"No stubbed response for {request.Method} {uri.AbsolutePath}.");
        }

        HttpResponseMessage response = route.Respond(request);
        response.RequestMessage ??= request;
        return response;
    }

    private sealed record Route(HttpMethod Method, string Path, Func<HttpRequestMessage, HttpResponseMessage> Respond)
    {
        public bool Matches(HttpMethod method, string path) =>
            Method == method && (Path.EndsWith('*')
                ? path.StartsWith(Path[..^1], StringComparison.Ordinal)
                : string.Equals(path, Path, StringComparison.Ordinal));
    }
}
