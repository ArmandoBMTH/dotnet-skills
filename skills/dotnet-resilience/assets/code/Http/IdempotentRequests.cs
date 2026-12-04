using System.Buffers;

namespace MyApp.Resilience.Http;

/// <summary>
/// Decides which outbound requests may be sent again after a failure.
/// </summary>
/// <remarks>
/// A failed attempt may still have reached the server, so only requests whose repetition has no further effect are
/// retried: the idempotent methods of RFC 9110 (GET, HEAD, OPTIONS, TRACE, PUT, DELETE) and POST or PATCH requests that
/// carry an <c>Idempotency-Key</c> header, which tells a server that supports it to apply the operation once.
/// </remarks>
public static class IdempotentRequests
{
    /// <summary>
    /// The header that identifies one logical operation across retries.
    /// </summary>
    public const string HeaderName = "Idempotency-Key";

    private static readonly SearchValues<char> s_allowed =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_");

    /// <summary>
    /// Adds the <c>Idempotency-Key</c> header, so the request is retried after transient failures. Derive the key from the
    /// operation (an order or message identifier), not from the attempt, so a redelivery of the same operation reuses it.
    /// </summary>
    /// <param name="request">The request to send.</param>
    /// <param name="key">The operation's key: 16 to 64 letters, digits, '-' or '_', such as a UUID (the format servers
    /// validate in the dotnet-input-validation skill).</param>
    /// <returns>The same request, for chaining.</returns>
    /// <exception cref="ArgumentException">The key has another length or other characters.</exception>
    public static HttpRequestMessage WithIdempotencyKey(this HttpRequestMessage request, string key)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (key.Length is < 16 or > 64 || key.AsSpan().ContainsAnyExcept(s_allowed))
        {
            throw new ArgumentException("The idempotency key must be 16 to 64 letters, digits, '-' or '_' (a UUID, for example).", nameof(key));
        }

        request.Headers.Remove(HeaderName);
        request.Headers.Add(HeaderName, key);
        return request;
    }

    /// <summary>
    /// Returns whether sending <paramref name="request"/> again cannot apply its effect twice.
    /// </summary>
    /// <param name="request">The request that failed.</param>
    /// <returns><see langword="true"/> for idempotent methods and for requests with an <c>Idempotency-Key</c>.</returns>
    public static bool CanRetry(HttpRequestMessage request)
    {
        ArgumentNullException.ThrowIfNull(request);
        HttpMethod method = request.Method;
        return method == HttpMethod.Get
            || method == HttpMethod.Head
            || method == HttpMethod.Options
            || method == HttpMethod.Trace
            || method == HttpMethod.Put
            || method == HttpMethod.Delete
            || request.Headers.Contains(HeaderName);
    }
}
