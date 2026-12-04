using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;
using EnterprisePlatform.BuildingBlocks.Presentation.Http.Authorization;
using EnterprisePlatform.BuildingBlocks.Presentation.Http.Versioning;

namespace EnterprisePlatform.BuildingBlocks.Presentation;

/// <summary>
/// Registers the shared presentation services.
/// </summary>
public static class PresentationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the current user and permission checker from the HTTP request, Problem Details and one OpenAPI document
    /// per version and audience.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddPresentationBuildingBlocks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IPermissionChecker, ClaimsPermissionChecker>();
        services.AddOptions<PermissionOptions>().Bind(configuration.GetSection(PermissionOptions.SectionName));
        services.AddProblemDetails();
        foreach (string document in ApiDocuments.All())
        {
            services.AddOpenApi(document);
        }

        return services;
    }
}
