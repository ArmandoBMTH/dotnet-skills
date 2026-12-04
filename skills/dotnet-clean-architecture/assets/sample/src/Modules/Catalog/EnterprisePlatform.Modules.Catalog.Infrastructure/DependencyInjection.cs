using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using EnterprisePlatform.Modules.Catalog.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Catalog.Application.Features.Products.Queries.GetProductById;
using EnterprisePlatform.Modules.Catalog.Domain.Products.Repositories;
using EnterprisePlatform.Modules.Catalog.Infrastructure.Persistence;
using EnterprisePlatform.Modules.Catalog.Infrastructure.Persistence.ReadModels.Products;
using EnterprisePlatform.Modules.Catalog.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.Modules.Catalog.Infrastructure;

/// <summary>
/// Registers this module's adapters.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the context in its schema, the unit of work, repositories, readers, the outbox processor, the inbox
    /// handlers of other modules' events and the database health check.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="connectionStringName">The connection string of this module's database.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddCatalogInfrastructure(this IServiceCollection services, IConfiguration configuration, string connectionStringName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddModuleDbContext<CatalogDbContext>(configuration, connectionStringName, Schemas.Catalog);
        services.AddScoped<ICatalogUnitOfWork, CatalogUnitOfWork>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IGetProductByIdReader, GetProductByIdReader>();
        services.AddInboxHandlers<CatalogDbContext>(typeof(Application.DependencyInjection).Assembly);
        services.AddModuleOutbox<CatalogDbContext>(configuration.GetSection("Modules:Catalog:Outbox"));
        services.AddHealthChecks().AddDbContextCheck<CatalogDbContext>("catalog-database", tags: ["dependencies"]);
        return services;
    }
}
