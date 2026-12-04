using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;

namespace Sample.Orders;

/// <summary>
/// A dependency failed after the resilience pipeline gave up, or answered with an error this service cannot handle.
/// </summary>
/// <param name="dependency">The dependency name, for logs.</param>
/// <param name="retryAfter">How long the dependency asked callers to wait, if it said so.</param>
public sealed class DependencyUnavailableException(string dependency, TimeSpan? retryAfter)
    : Exception($"The dependency '{dependency}' is unavailable.")
{
    /// <summary>
    /// Gets how long the dependency asked callers to wait, if it said so.
    /// </summary>
    public TimeSpan? RetryAfter { get; } = retryAfter;

    /// <summary>
    /// Throws when <paramref name="response"/> is a server error, 408 or 429 that the pipeline returned after its retries.
    /// </summary>
    /// <param name="response">The final response.</param>
    /// <param name="dependency">The dependency name.</param>
    /// <exception cref="DependencyUnavailableException">The dependency is unavailable.</exception>
    /// <exception cref="HttpRequestException">Any other unsuccessful status (a bug or a contract change).</exception>
    public static void ThrowIfUnavailable(HttpResponseMessage response, string dependency)
    {
        int status = (int)response.StatusCode;
        if (status is 408 or 429 or >= 500)
        {
            throw new DependencyUnavailableException(dependency, response.Headers.RetryAfter?.Delta);
        }

        response.EnsureSuccessStatusCode();
    }
}

/// <summary>
/// Answers 503 with <c>Retry-After</c> and Problem Details when a dependency is unavailable, so clients back off instead
/// of retrying at once, and the cause stays in the logs only.
/// </summary>
/// <param name="problemDetails">The Problem Details writer.</param>
/// <param name="logger">The logger.</param>
public sealed partial class DependencyUnavailableExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<DependencyUnavailableExceptionHandler> logger) : IExceptionHandler
{
    private static readonly TimeSpan s_defaultRetryAfter = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        TimeSpan? retryAfter = exception switch
        {
            DependencyUnavailableException unavailable => unavailable.RetryAfter ?? s_defaultRetryAfter,
            BrokenCircuitException broken => broken.RetryAfter ?? s_defaultRetryAfter,
            RateLimiterRejectedException rejected => rejected.RetryAfter ?? s_defaultRetryAfter,
            // A status code means the dependency answered: a 4xx is a contract problem (500), not an outage.
            TimeoutRejectedException or HttpRequestException { StatusCode: null } or RetryLimitExceededException => s_defaultRetryAfter,
            _ => null,
        };
        if (retryAfter is not { } wait)
        {
            return false;
        }

        LogDependencyUnavailable(logger, exception);
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = Math.Ceiling(wait.TotalSeconds).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            // The exception is not passed: no customization can copy its message into the response (dotnet-problem-details).
            HttpContext = httpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Detail = "A service this operation depends on is unavailable; try again later.",
            },
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A dependency is unavailable; answering 503")]
    private static partial void LogDependencyUnavailable(ILogger logger, Exception exception);
}
