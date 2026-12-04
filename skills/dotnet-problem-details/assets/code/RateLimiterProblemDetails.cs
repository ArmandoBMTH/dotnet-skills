using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace MyApp.Problems;

/// <summary>
/// Writes the 429 response of the rate limiter as problem details with a <c>Retry-After</c> header.
/// </summary>
/// <remarks>
/// Assign it to <c>RateLimiterOptions.OnRejected</c>. Without it, the rate limiter answers
/// <c>RateLimiterOptions.RejectionStatusCode</c>, which is 503 by default, with no body; with status code pages and
/// <c>RejectionStatusCode = 429</c>, the problem has no <c>type</c> and no <c>Retry-After</c>. Limiters that cannot estimate
/// a retry time (the concurrency limiter) produce no <c>Retry-After</c>.
/// </remarks>
public static class RateLimiterProblemDetails
{
    /// <summary>
    /// The type of the 429 problem: the definition of the status code in RFC 6585.
    /// </summary>
    public const string TooManyRequestsType = "https://www.rfc-editor.org/rfc/rfc6585#section-4";

    /// <summary>
    /// Writes the rejection as a 429 problem.
    /// </summary>
    /// <param name="context">The context of the rejected request.</param>
    /// <param name="cancellationToken">A token to cancel the write.</param>
    /// <returns>A task that completes when the response is written.</returns>
    public static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        HttpContext httpContext = context.HttpContext;
        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        bool hasRetryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter);
        if (hasRetryAfter)
        {
            int seconds = (int)Math.Ceiling(retryAfter.TotalSeconds);
            httpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        // The client is gone: the status code is enough, there is no one to read a body.
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        if (httpContext.RequestServices.GetService(typeof(IProblemDetailsService)) is IProblemDetailsService problemDetailsService)
        {
            await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails =
                {
                    Type = TooManyRequestsType,
                    Status = StatusCodes.Status429TooManyRequests,
                    Detail = hasRetryAfter
                        ? "Too many requests. Wait for the time in the Retry-After header before retrying."
                        : "Too many requests. Retry later.",
                },
            }).ConfigureAwait(false);
        }
    }
}
