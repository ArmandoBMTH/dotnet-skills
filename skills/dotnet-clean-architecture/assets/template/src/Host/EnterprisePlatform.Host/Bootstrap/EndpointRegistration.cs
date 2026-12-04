using EnterprisePlatform.BuildingBlocks.Infrastructure;

namespace EnterprisePlatform.Host.Bootstrap;

/// <summary>
/// Maps the probes, the OpenAPI documents and every module's endpoints.
/// </summary>
internal static class EndpointRegistration
{
    /// <summary>
    /// Maps the platform endpoints.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application.</returns>
    public static WebApplication MapPlatformEndpoints(this WebApplication app)
    {
        // The orchestrator calls the probes without a token (dotnet-resilience).
        app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
        app.MapHealthChecks("/health/dependencies", new() { Predicate = check => check.Tags.Contains("dependencies") });

        // OpenAPI documents (/openapi/v1-web.json...) only in development; the build exports them to contracts/openapi.
        if (app.Environment.IsDevelopment())
        {
            // security-scan: ignore SEC012 (development only; production publishes no document, dotnet-owasp-security).
            app.MapOpenApi().AllowAnonymous();
        }

        app.MapModules(ModuleRegistration.Modules);
        return app;
    }
}
