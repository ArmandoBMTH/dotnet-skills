using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using EnterprisePlatform.BuildingBlocks.Application.Behaviors;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.BuildingBlocks.Application;

/// <summary>
/// Registers the pipeline behaviors shared by every module.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the behaviors in pipeline order (the first is the outermost): logging, performance, authorization,
    /// validation, idempotency and transaction, then the handler. Call it once, from the host.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddApplicationBuildingBlocks(this IServiceCollection services)
    {
        services.AddOptions<PerformanceBehaviorOptions>();
        services.AddOptions<IdempotencyBehaviorOptions>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(PerformanceBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(IdempotencyBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TransactionBehavior<,>));
        return services;
    }
}
