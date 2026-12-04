using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using EnterprisePlatform.Modules.Orders.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Queries.GetOrderById;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Repositories;
using EnterprisePlatform.Modules.Orders.Infrastructure.Persistence;
using EnterprisePlatform.Modules.Orders.Infrastructure.Persistence.ReadModels.Orders;
using EnterprisePlatform.Modules.Orders.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Modules.Orders.Infrastructure;

/// <summary>
/// Registers this module's adapters.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the context in its schema, the unit of work, repositories, readers, the inbox handlers of other modules'
    /// events, the outbox processor and the database health check.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="connectionStringName">The connection string of this module's database.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddOrdersInfrastructure(this IServiceCollection services, IConfiguration configuration, string connectionStringName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddModuleDbContext<OrdersDbContext>(configuration, connectionStringName, Schemas.Orders);
        services.AddScoped<IOrdersUnitOfWork, OrdersUnitOfWork>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IGetOrderByIdReader, GetOrderByIdReader>();
        services.AddInboxHandlers<OrdersDbContext>(typeof(Application.DependencyInjection).Assembly);
        services.AddModuleOutbox<OrdersDbContext>(configuration.GetSection("Modules:Orders:Outbox"));
        services.AddHealthChecks().AddDbContextCheck<OrdersDbContext>("orders-database", tags: ["dependencies"]);
        return services;
    }
}
