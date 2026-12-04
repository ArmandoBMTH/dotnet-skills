namespace MyApp.ServerSentEvents;

/// <summary>
/// Endpoint conventions for server-sent event endpoints.
/// </summary>
public static class SseEndpointConventionBuilderExtensions
{
    /// <summary>
    /// The header that tells nginx and compatible proxies not to buffer the response.
    /// </summary>
    public const string ProxyBufferingHeaderName = "X-Accel-Buffering";

    extension<TBuilder>(TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        /// <summary>
        /// Marks an endpoint as a server-sent event stream: no request timeout from the request timeouts middleware, and the
        /// <c>X-Accel-Buffering: no</c> header so proxies forward every event as soon as it is written.
        /// </summary>
        /// <remarks>
        /// <c>TypedResults.ServerSentEvents</c> already sets <c>text/event-stream</c>, <c>Cache-Control: no-cache,no-store</c>
        /// and <c>Content-Encoding: identity</c> (so response compression skips it) and disables response buffering.
        /// </remarks>
        /// <returns>The same builder, for chaining.</returns>
        public TBuilder WithServerSentEvents()
        {
            builder.DisableRequestTimeout();
            builder.AddEndpointFilter(static async (context, next) =>
            {
                context.HttpContext.Response.Headers[ProxyBufferingHeaderName] = "no";
                return await next(context).ConfigureAwait(false);
            });
            return builder;
        }
    }
}
