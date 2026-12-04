using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

namespace MyApp.Problems;

/// <summary>
/// Turns exceptions that reach the exception handler middleware into problem details without exposing their content.
/// </summary>
/// <remarks>
/// <para>
/// Expected failures never get here: they travel as <c>Result</c> values (the <c>csharp-result-pattern</c> skill). This
/// handler covers the unexpected and the malformed requests that ASP.NET Core reports as exceptions:
/// </para>
/// <list type="bullet">
/// <item><description><see cref="BadHttpRequestException"/>: its own status code (400, 413, 415...) and the default title.</description></item>
/// <item><description>An exception mapped by <c>ExceptionHandlerOptions.StatusCodeSelector</c>: the error status the selector
/// chose (the middleware sets it before calling the handler).</description></item>
/// <item><description>Any other exception: 500 with the default title, no message, no stack trace, logged as an error.</description></item>
/// </list>
/// <para>
/// A request the client aborted never reaches the handler: the middleware itself answers 499 and logs it at debug level.
/// </para>
/// <para>
/// Since .NET 10 the middleware does not log exceptions that a handler reports as handled, so this handler logs them,
/// with the same trace identifier the response carries in <c>traceId</c> (the <c>ProblemTraceId</c> field: the full W3C
/// activity id, or the request identifier without an activity). The <c>TraceId</c> field of the logging scope keeps its
/// own meaning, the 32-character trace id (<c>dotnet-opentelemetry</c>).
/// </para>
/// </remarks>
/// <param name="problemDetailsService">The service that writes problem details.</param>
/// <param name="logger">The logger.</param>
public sealed partial class ProblemExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ProblemExceptionHandler> logger) : IExceptionHandler
{
    /// <inheritdoc/>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);
        string traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        int currentStatusCode = httpContext.Response.StatusCode;
        int statusCode;
        if (exception is BadHttpRequestException badRequest)
        {
            statusCode = badRequest.StatusCode;
            LogBadRequest(logger, statusCode, traceId);
        }
        else if (currentStatusCode is >= 400 and <= 599)
        {
            // 500 by default, or the status chosen by ExceptionHandlerOptions.StatusCodeSelector.
            statusCode = currentStatusCode;
            LogUnhandledException(logger, exception, statusCode, traceId);
        }
        else
        {
            statusCode = StatusCodes.Status500InternalServerError;
            LogUnhandledException(logger, exception, statusCode, traceId);
        }

        httpContext.Response.StatusCode = statusCode;

        // The exception is not passed to the writer: no writer or customization can copy its message into the response.
        await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = { Status = statusCode },
        }).ConfigureAwait(false);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Malformed request rejected with status {StatusCode} (trace {ProblemTraceId}).")]
    private static partial void LogBadRequest(ILogger logger, int statusCode, string problemTraceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception answered with status {StatusCode} (trace {ProblemTraceId}).")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception, int statusCode, string problemTraceId);
}
