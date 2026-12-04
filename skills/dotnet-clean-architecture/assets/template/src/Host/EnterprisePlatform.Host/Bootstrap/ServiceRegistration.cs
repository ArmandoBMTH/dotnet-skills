using System.Text.Json.Serialization;
using EnterprisePlatform.BuildingBlocks.Application;
using EnterprisePlatform.BuildingBlocks.Infrastructure;
using EnterprisePlatform.BuildingBlocks.Presentation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace EnterprisePlatform.Host.Bootstrap;

/// <summary>
/// Registers the building blocks, the modules and the host-wide services.
/// </summary>
internal static class ServiceRegistration
{
    /// <summary>
    /// Registers every service of the platform.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder.</returns>
    public static WebApplicationBuilder AddPlatformServices(this WebApplicationBuilder builder)
    {
        IServiceCollection services = builder.Services;
        services.AddApplicationBuildingBlocks();
        services.AddInfrastructureBuildingBlocks();
        services.AddPresentationBuildingBlocks(builder.Configuration);
        services.AddModules(builder.Configuration, ModuleRegistration.Modules);

        // Strict JSON, as in dotnet-owasp-security: unknown and duplicate members, numbers in strings and deep nesting
        // are rejected.
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            options.SerializerOptions.AllowDuplicateProperties = false;
            options.SerializerOptions.RespectNullableAnnotations = true;
            options.SerializerOptions.RespectRequiredConstructorParameters = true;
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            options.SerializerOptions.MaxDepth = 32;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        });

        // Access tokens of the identity provider (Keycloak, Auth0...): issuer and audiences from
        // Authentication:Schemes:Bearer. Claims keep their token names (dotnet-owasp-security; dotnet-auth0 for Auth0).
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters.NameClaimType = "sub";
            options.TokenValidationParameters.RoleClaimType = "roles";
            options.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
            options.TokenValidationParameters.ClockSkew = TimeSpan.FromMinutes(1);
        });

        // Deny by default: an endpoint without its own policy requires an authenticated caller.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        // Probes check nothing shared (dotnet-resilience); module checks are tagged "dependencies".
        services.AddHealthChecks();

        // With a 5-second preStop and the final telemetry export, shutdown stays below a 30-second grace period.
        services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(20));
        return builder;
    }
}
