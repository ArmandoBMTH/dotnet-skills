using System.Text.Json;

namespace MyApp.Problems.Client;

/// <summary>
/// Reads problem details responses (RFC 9457) from <see cref="HttpResponseMessage"/> defensively.
/// </summary>
public static class ProblemResponseReader
{
    /// <summary>
    /// The media type of JSON problem details.
    /// </summary>
    public const string MediaType = "application/problem+json";

    /// <summary>
    /// The default maximum size of a problem body: 64 KiB.
    /// </summary>
    public const int DefaultMaxBytes = 64 * 1024;

    private const string AboutBlank = "about:blank";

    private static readonly byte[] s_utf8ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Reads the body as problem details when the response declares <c>application/problem+json</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Members with an unexpected JSON type are ignored, as RFC 9457 requires; a body with duplicate members is rejected; a
    /// relative <c>type</c> is resolved against the request URI, or kept as it is when there is no absolute request URI.
    /// A UTF-8 byte order mark is tolerated. The status is taken from the HTTP response, not from the advisory
    /// <c>status</c> member.
    /// </para>
    /// <para>
    /// <paramref name="maxBytes"/> bounds what this method reads. To bound what the <see cref="HttpClient"/> buffers, send
    /// the request with <see cref="HttpCompletionOption.ResponseHeadersRead"/> or set
    /// <see cref="HttpClient.MaxResponseContentBufferSize"/>; otherwise the whole body is already in memory.
    /// </para>
    /// </remarks>
    /// <param name="response">The HTTP response.</param>
    /// <param name="maxBytes">The maximum size of the body; larger bodies are not read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The problem, or <see langword="null"/> when the response is not a readable JSON problem.</returns>
    public static async Task<ProblemResponse?> ReadProblemAsync(
        this HttpResponseMessage response,
        int maxBytes = DefaultMaxBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (!string.Equals(mediaType, MediaType, StringComparison.OrdinalIgnoreCase)
            || response.Content.Headers.ContentLength > maxBytes)
        {
            return null;
        }

        byte[]? body = await ReadLimitedAsync(response.Content, maxBytes, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return null;
        }

        try
        {
            ReadOnlyMemory<byte> json = body.AsSpan().StartsWith(s_utf8ByteOrderMark) ? body.AsMemory(s_utf8ByteOrderMark.Length) : body;
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? Create((int)response.StatusCode, document.RootElement, response.RequestMessage?.RequestUri)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ProblemResponse Create(int status, JsonElement root, Uri? requestUri)
    {
        string type = AboutBlank;
        string? title = null;
        string? detail = null;
        string? instance = null;
        Dictionary<string, JsonElement> extensions = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
        {
            string? text = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            switch (property.Name)
            {
                case "type":
                    type = ResolveType(text, requestUri) ?? type;
                    break;
                case "title":
                    title = text;
                    break;
                case "detail":
                    detail = text;
                    break;
                case "instance":
                    instance = text;
                    break;
                case "status":
                    // Advisory: the HTTP status code of the response is authoritative.
                    break;
                default:
                    extensions[property.Name] = property.Value.Clone();
                    break;
            }
        }

        return new ProblemResponse(status, type, title, detail, instance, extensions);
    }

    private static string? ResolveType(string? type, Uri? requestUri)
    {
        if (string.IsNullOrEmpty(type) || !Uri.TryCreate(type, UriKind.RelativeOrAbsolute, out Uri? uri))
        {
            return null;
        }

        if (uri.IsAbsoluteUri)
        {
            return uri.OriginalString;
        }

        // Without an absolute base the relative reference is still the identifier the server sent.
        return requestUri is { IsAbsoluteUri: true } && Uri.TryCreate(requestUri, uri, out Uri? resolved)
            ? resolved.AbsoluteUri
            : type;
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
