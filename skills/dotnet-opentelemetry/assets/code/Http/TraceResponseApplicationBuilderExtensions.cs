using System.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace MyApp.Observability.Http;

/// <summary>
/// Returns the trace context of each response to the client, so a browser or a support ticket can quote the exact trace.
/// </summary>
public static class TraceResponseApplicationBuilderExtensions
{
    /// <summary>
    /// The response header that carries the trace context.
    /// </summary>
    public const string ServerTimingHeaderName = "Server-Timing";

    extension(IApplicationBuilder app)
    {
        /// <summary>
        /// Adds <c>Server-Timing: traceparent;desc="00-&lt;trace-id&gt;-&lt;span-id&gt;-&lt;flags&gt;"</c> to every response.
        /// </summary>
        /// <remarks>
        /// <c>Server-Timing</c> is readable by browser code through the Resource Timing API, and the OpenTelemetry
        /// JavaScript document-load instrumentation uses this entry to link the page load to the server trace. Cross-origin
        /// callers also need <c>Timing-Allow-Origin</c> for the timing API, and CORS <c>WithExposedHeaders("Server-Timing")</c>
        /// to read it from <c>fetch</c>. Place it after <c>UseRouting</c> or anywhere after the request activity starts.
        /// </remarks>
        /// <returns>The same builder, for chaining.</returns>
        public IApplicationBuilder UseServerTimingTraceparent() => app.Use(static (context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                HttpContext httpContext = (HttpContext)state;
                Activity? activity = httpContext.Features.Get<IHttpActivityFeature>()?.Activity;
                if (activity is { IdFormat: ActivityIdFormat.W3C })
                {
                    httpContext.Response.Headers.Append(ServerTimingHeaderName, $"traceparent;desc=\"{activity.Id}\"");
                }

                return Task.CompletedTask;
            }, context);
            return next(context);
        });
    }
}
