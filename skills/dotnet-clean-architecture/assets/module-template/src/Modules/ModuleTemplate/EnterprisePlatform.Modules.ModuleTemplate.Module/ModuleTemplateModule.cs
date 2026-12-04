using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using EnterprisePlatform.Modules.ModuleTemplate.Application;
using EnterprisePlatform.Modules.ModuleTemplate.Infrastructure;
using EnterprisePlatform.Modules.ModuleTemplate.Presentation;
using EnterprisePlatform.Modules.ModuleTemplate.Presentation.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Modules.ModuleTemplate;

/// <summary>
/// Composes the module's layers for the host.
/// </summary>
public sealed class ModuleTemplateModule : IModule
{
    /// <inheritdoc />
    public string Name => "ModuleTemplate";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ModuleTemplateModuleOptions options = configuration.GetSection(ModuleTemplateModuleOptions.SectionName).Get<ModuleTemplateModuleOptions>() ?? new();
        services.AddModuleTemplateApplication();
        services.AddModuleTemplateInfrastructure(configuration, options.ConnectionStringName);
        services.AddModuleTemplatePresentation();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapModuleTemplateEndpoints();
}
