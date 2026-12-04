using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Modules.ModuleTemplate.Presentation;

/// <summary>
/// Registers this module's presentation services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers authorization policies, gRPC services, consumers and MCP tools of this module, when it has them.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddModuleTemplatePresentation(this IServiceCollection services) => services;
}
