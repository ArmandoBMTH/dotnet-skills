using Microsoft.AspNetCore.Mvc;

namespace MyApp.Problems;

/// <summary>
/// Applies the API conventions to every problem details response written through <see cref="IProblemDetailsService"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><c>instance</c>: the escaped request path when the endpoint set none. RFC 9457 recommends absolute URIs and
/// permits relative references with the full path, which avoids exposing the host name behind a proxy. The path identifies
/// the target resource, not a unique occurrence; correlate occurrences with <c>traceId</c>. Never <c>"POST /orders"</c>,
/// which is not a URI reference.</description></item>
/// <item><description><c>type</c> and <c>title</c>: taken from the <see cref="ProblemTypeCatalog"/> when the response carries
/// an <c>errorCodes</c> extension with a registered code for the same status, unless the endpoint set its own type.</description></item>
/// </list>
/// ASP.NET Core already adds <c>traceId</c> and the default type and title of each status code.
/// </remarks>
public static class ProblemDetailsConventions
{
    /// <summary>
    /// The name of the extension that lists the stable error codes of the response.
    /// </summary>
    public const string ErrorCodesExtension = "errorCodes";

    // ASP.NET Core's default types link to the RFC that defines each status code.
    // Most of them point to RFC 9110, 422 points to RFC 4918, and some codes such as 429 have no default type.
    private const string DefaultTypePrefix = "https://tools.ietf.org/html/rfc";
    private const string AboutBlank = "about:blank";

    /// <summary>
    /// Applies the conventions to a problem details response.
    /// </summary>
    /// <param name="context">The context of the response being written.</param>
    /// <param name="catalog">The problem types of the API; <see langword="null"/> keeps the default types.</param>
    public static void Apply(ProblemDetailsContext context, ProblemTypeCatalog? catalog)
    {
        ArgumentNullException.ThrowIfNull(context);
        ProblemDetails problem = context.ProblemDetails;
        HttpRequest request = context.HttpContext.Request;
        problem.Instance ??= (request.PathBase + request.Path).ToUriComponent();

        bool hasDefaultType = problem.Type is null
            || problem.Type == AboutBlank
            || problem.Type.StartsWith(DefaultTypePrefix, StringComparison.Ordinal);
        if (catalog is null || !hasDefaultType || !problem.Extensions.TryGetValue(ErrorCodesExtension, out object? value) || value is not IEnumerable<string?> codes)
        {
            return;
        }

        foreach (string? code in codes)
        {
            if (!string.IsNullOrEmpty(code) && catalog.TryGet(code, out ProblemType? problemType) && problemType.Status == problem.Status)
            {
                problem.Type = problemType.Type.AbsoluteUri;
                problem.Title = problemType.Title;
                return;
            }
        }
    }
}
