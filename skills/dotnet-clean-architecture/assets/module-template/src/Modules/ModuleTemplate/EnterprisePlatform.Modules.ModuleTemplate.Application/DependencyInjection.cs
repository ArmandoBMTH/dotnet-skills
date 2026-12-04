using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.Modules.ModuleTemplate.Application.PublicApi;
using EnterprisePlatform.Modules.ModuleTemplate.Contracts.PublicApi;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Modules.ModuleTemplate.Application;

/// <summary>
/// Registers this module's use cases.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the handlers, validators and domain event handlers of this assembly, and the public API.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddModuleTemplateApplication(this IServiceCollection services)
    {
        // Handlers are internal: Scrutor registers them from this assembly (MIT).
        services.Scan(scan => scan
            .FromAssemblies(typeof(DependencyInjection).Assembly)
            .AddClasses(
                classes => classes.AssignableToAny(typeof(ICommandHandler<,>), typeof(IQueryHandler<,>), typeof(IValidator<>), typeof(IDomainEventHandler<>)),
                publicOnly: false)
            .AsImplementedInterfaces()
            .WithScopedLifetime());
        services.AddScoped<IModuleTemplateApi, ModuleTemplateApi>();
        return services;
    }
}
