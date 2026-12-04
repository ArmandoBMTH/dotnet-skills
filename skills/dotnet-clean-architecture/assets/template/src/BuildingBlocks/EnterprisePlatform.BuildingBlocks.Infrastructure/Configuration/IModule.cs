namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;

/// <summary>
/// The composition root of one module, implemented by its <c>Module</c> project (<c>OrdersModule</c>). The host knows
/// modules only through this interface.
/// </summary>
public interface IModule
{
    /// <summary>
    /// Gets the module name, used for configuration (<c>Modules:{Name}</c>), logs and OpenAPI tags.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Registers the module's services: every layer's <c>DependencyInjection</c>, its context, outbox and health checks.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    void AddServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>
    /// Maps the module's endpoints (HTTP, gRPC, real-time, MCP).
    /// </summary>
    /// <param name="endpoints">The route builder.</param>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
