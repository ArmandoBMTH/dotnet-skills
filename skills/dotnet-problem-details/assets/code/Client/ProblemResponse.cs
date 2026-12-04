using System.Text.Json;

namespace MyApp.Problems.Client;

/// <summary>
/// Represents a problem details response (RFC 9457) received from another API.
/// </summary>
/// <remarks>
/// Every member is untrusted data from the other system. Decide with <see cref="Status"/>, <see cref="Type"/> and
/// <see cref="ErrorCodes"/>; never show <see cref="Title"/> or <see cref="Detail"/> to your own users or copy them into your
/// own errors, and never parse <see cref="Detail"/>.
/// </remarks>
/// <param name="Status">The status code of the HTTP response, which is authoritative over the advisory <c>status</c> member.</param>
/// <param name="Type">The absolute problem type URI; <c>about:blank</c> when the member is absent.</param>
/// <param name="Title">The title, or <see langword="null"/> when absent or not a string.</param>
/// <param name="Detail">The occurrence-specific explanation, or <see langword="null"/>.</param>
/// <param name="Instance">The occurrence identifier, or <see langword="null"/>.</param>
/// <param name="Extensions">The extension members, unknown ones included, which clients must ignore unless they understand them.</param>
public sealed record ProblemResponse(
    int Status,
    string Type,
    string? Title,
    string? Detail,
    string? Instance,
    IReadOnlyDictionary<string, JsonElement> Extensions)
{
    /// <summary>
    /// Gets the stable error codes of the <c>errorCodes</c> extension, or an empty list when it is absent or malformed.
    /// </summary>
    public IReadOnlyList<string> ErrorCodes
    {
        get
        {
            if (!Extensions.TryGetValue("errorCodes", out JsonElement element) || element.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            List<string> codes = [];
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } code)
                {
                    codes.Add(code);
                }
            }

            return codes;
        }
    }
}
