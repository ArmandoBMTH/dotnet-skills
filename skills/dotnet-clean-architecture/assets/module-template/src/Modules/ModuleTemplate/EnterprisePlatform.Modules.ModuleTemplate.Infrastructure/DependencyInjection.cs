using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using EnterprisePlatform.Modules.ModuleTemplate.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.ModuleTemplate.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Modules.ModuleTemplate.Infrastructure;

/// <summary>
/// Registers this module's adapters.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the context in its schema, the unit of work, the inbox handlers of other modules' events, the outbox
    /// processor and the database health check.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="connectionStringName">The connection string of this module's database.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddModuleTemplateInfrastructure(this IServiceCollection services, IConfiguration configuration, string connectionStringName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddModuleDbContext<ModuleTemplateDbContext>(configuration, connectionStringName, Schemas.ModuleTemplate);
        services.AddScoped<IModuleTemplateUnitOfWork, ModuleTemplateUnitOfWork>();
        services.AddInboxHandlers<ModuleTemplateDbContext>(typeof(Application.DependencyInjection).Assembly);
        services.AddModuleOutbox<ModuleTemplateDbContext>(configuration.GetSection("Modules:ModuleTemplate:Outbox"));
        services.AddHealthChecks().AddDbContextCheck<ModuleTemplateDbContext>("module-template-database", tags: ["dependencies"]);
        return services;
    }
}
