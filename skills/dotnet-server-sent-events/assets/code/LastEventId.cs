using System.Buffers;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MyApp.ServerSentEvents;

/// <summary>
/// Reads the position a client resumes from: the <c>Last-Event-ID</c> header that browsers send when they reconnect, or the
/// <c>lastEventId</c> query parameter for the first connection after loading a snapshot.
/// </summary>
/// <remarks>
/// The value is untrusted input. Only identifiers in the format the server issues are accepted: up to
/// <see cref="MaxLength"/> characters among letters, digits and <c>. _ : -</c>, which covers hub identifiers and Valkey
/// stream identifiers. An empty value means "no position", as in the specification.
/// </remarks>
public static class LastEventId
{
    /// <summary>
    /// The header browsers send when they reconnect.
    /// </summary>
    public const string HeaderName = "Last-Event-ID";

    /// <summary>
    /// The query parameter for the first connection, since a browser cannot set headers on an <c>EventSource</c>.
    /// </summary>
    public const string QueryParameterName = "lastEventId";

    /// <summary>
    /// The maximum length of an accepted identifier.
    /// </summary>
    public const int MaxLength = 128;

    /// <summary>
    /// The stable error code of an invalid position, reported in the <c>errorCodes</c> extension.
    /// </summary>
    public const string InvalidErrorCode = "LastEventId.Invalid";

    private static readonly string[] s_invalidErrorCodes = [InvalidErrorCode];

    private static readonly SearchValues<char> s_allowedCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._:-");

    /// <summary>
    /// Reads and validates the position of the client; the header wins over the query parameter.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="lastEventId">The position, or <see langword="null"/> when the client sent none.</param>
    /// <returns><see langword="false"/> when a value was sent but is not valid: answer 400.</returns>
    public static bool TryRead(HttpRequest request, out string? lastEventId)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? value = request.Headers[HeaderName].Count switch
        {
            0 => request.Query[QueryParameterName].Count switch
            {
                0 => null,
                1 => request.Query[QueryParameterName][0],
                _ => "\0",
            },
            1 => request.Headers[HeaderName][0],
            _ => "\0",
        };

        if (string.IsNullOrEmpty(value))
        {
            lastEventId = null;
            return true;
        }

        if (IsValid(value))
        {
            lastEventId = value;
            return true;
        }

        lastEventId = null;
        return false;
    }

    /// <summary>
    /// Builds the 400 response for a position that <see cref="TryRead"/> rejected: the field as the client sent it (the
    /// header or the query parameter) and the stable <see cref="InvalidErrorCode"/> in <c>errorCodes</c>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The validation problem to return before the stream starts.</returns>
    public static ValidationProblem ToValidationProblem(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string field = request.Headers[HeaderName].Count > 0 ? HeaderName : QueryParameterName;
        return TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { [field] = ["The last event identifier is not valid."] },
            extensions: new Dictionary<string, object?> { ["errorCodes"] = s_invalidErrorCodes });
    }

    /// <summary>
    /// Checks the length and characters of an identifier.
    /// </summary>
    /// <param name="value">The identifier.</param>
    /// <returns><see langword="true"/> when the identifier has an accepted format.</returns>
    public static bool IsValid(string value) =>
        value.Length is > 0 and <= MaxLength && !value.AsSpan().ContainsAnyExcept(s_allowedCharacters);
}
