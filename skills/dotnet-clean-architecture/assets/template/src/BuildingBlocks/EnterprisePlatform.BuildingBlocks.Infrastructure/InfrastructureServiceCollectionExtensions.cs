using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.InMemory;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure;

/// <summary>
/// Registers the shared infrastructure and composes the modules.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers the dispatcher, the in-process event bus and the clock. Replace the bus with a broker implementation
    /// (Messaging/RabbitMQ) when modules run in separate processes.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddInfrastructureBuildingBlocks(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IDispatcher, Dispatcher>();
        services.TryAddSingleton<IEventBus, InMemoryEventBus>();
        return services;
    }

    /// <summary>
    /// Registers every module's services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="modules">The modules of this host.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration, IReadOnlyList<IModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        foreach (IModule module in modules)
        {
            module.AddServices(services, configuration);
        }

        return services;
    }

    /// <summary>
    /// Maps every module's endpoints.
    /// </summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="modules">The modules of this host.</param>
    /// <returns>The same route builder.</returns>
    public static IEndpointRouteBuilder MapModules(this IEndpointRouteBuilder endpoints, IReadOnlyList<IModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        foreach (IModule module in modules)
        {
            module.MapEndpoints(endpoints);
        }

        return endpoints;
    }
}
