using Microsoft.Extensions.Options;

namespace MyApp.Security;

/// <summary>
/// Adds the HTTP security headers to every response.
/// </summary>
/// <param name="next">The next middleware in the pipeline.</param>
/// <param name="options">The security headers to apply.</param>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IOptions<SecurityHeadersOptions> options)
{
    private readonly SecurityHeadersOptions _options = options.Value;

    /// <summary>
    /// Registers the security headers to be written when the response starts, then invokes the next middleware.
    /// </summary>
    /// <param name="context">The context of the current request.</param>
    /// <returns>A task that completes when the rest of the pipeline has run.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = _options.ReferrerPolicy;
            headers["Permissions-Policy"] = _options.PermissionsPolicy;
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-site";
            headers["Content-Security-Policy"] = _options.ContentSecurityPolicy;
            headers.Remove("X-Powered-By");

            // Responses with user data: no proxy or browser should store them.
            if (_options.NoStoreForAuthenticatedResponses && context.User.Identity?.IsAuthenticated == true)
            {
                headers.CacheControl = "no-store";
            }

            return Task.CompletedTask;
        });
        return next(context);
    }
}
