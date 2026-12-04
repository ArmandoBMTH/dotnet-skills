using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace MyApp.Security;

/// <summary>
/// Provides the security baseline for an ASP.NET Core 10 API.
/// </summary>
/// <remarks>
/// Each block states the OWASP Top 10:2025 category it mitigates. Adjust the limits to the real usage of
/// the application.
/// </remarks>
public static class SecurityBaseline
{
    /// <summary>
    /// The name of the strict rate limiting policy for authentication endpoints.
    /// </summary>
    public const string StrictAuthPolicy = "auth-strict";

    /// <summary>
    /// Registers the security services: fallback authorization, Kestrel limits, strict JSON, rate limiting,
    /// HSTS, forwarded headers, Problem Details, antiforgery and the security headers options.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The configuration that provides the <c>Security</c> section.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddSecurityBaseline(this IServiceCollection services, IConfiguration configuration)
    {
        // A01 Broken Access Control: every endpoint requires an authenticated user unless [AllowAnonymous].
        // Registrations that set a stricter fallback policy (dotnet-auth0's AddAuth0Api) go after this call: the last wins.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        // A02 Security Misconfiguration / API4 Unrestricted Resource Consumption: do not advertise the
        // server, and keep the body limit at 1 MB, raising it only on upload endpoints.
        services.Configure<KestrelServerOptions>(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 1 * 1024 * 1024;
            kestrel.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
        });

        // A05 Injection / A08 Integrity: strict JSON (rejects unknown and duplicate members, missing required
        // members, null in non-nullable members, numbers sent as strings and undefined enum values; enums are read
        // and written by name). Minimal APIs only: controllers use AddControllers().AddJsonOptions with the same
        // settings.
        services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            json.SerializerOptions.AllowDuplicateProperties = false;
            json.SerializerOptions.RespectNullableAnnotations = true;
            json.SerializerOptions.RespectRequiredConstructorParameters = true;
            json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            json.SerializerOptions.MaxDepth = 32;
            json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        });

        // API4: global limit per user (or IP) and a strict one for authentication.
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // For a Problem Details body with Retry-After, also set
            // limiter.OnRejected = RateLimiterProblemDetails.OnRejectedAsync (dotnet-problem-details skill).
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 100, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            limiter.AddFixedWindowLimiter(StrictAuthPolicy, options =>
            {
                options.PermitLimit = 5;
                options.Window = TimeSpan.FromMinutes(1);
                options.QueueLimit = 0;
            });
        });

        // A02: HSTS (only sent over HTTPS); behind a proxy, trust only known proxies.
        services.AddHsts(hsts =>
        {
            hsts.MaxAge = TimeSpan.FromDays(730);
            hsts.IncludeSubDomains = true;
        });
        services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (string proxy in configuration.GetSection("Security:KnownProxies").Get<string[]>() ?? [])
            {
                forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
            }
        });

        // A10 Mishandling of Exceptional Conditions: uniform error responses, without internal details.
        services.AddProblemDetails();
        services.AddAntiforgery();
        services.AddOptions<SecurityHeadersOptions>().BindConfiguration("Security:Headers");
        return services;
    }

    /// <summary>
    /// Adds the security middleware to the request pipeline in the required order.
    /// </summary>
    /// <remarks>
    /// Order matters: proxies, errors, HSTS, headers, authentication, rate limiting, authorization and
    /// antiforgery.
    /// </remarks>
    /// <param name="app">The application to configure.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication UseSecurityBaseline(this WebApplication app)
    {
        app.UseForwardedHeaders();

        // In every environment: the registered exception handlers (503 for dependencies, the catch-all problem) must
        // behave the same in development; the environment is configuration, and only HSTS depends on it.
        app.UseExceptionHandler();
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseStatusCodePages();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseAuthentication();

        // After authentication, because the rate limiting partition uses the user.
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseAntiforgery();
        return app;
    }
}
