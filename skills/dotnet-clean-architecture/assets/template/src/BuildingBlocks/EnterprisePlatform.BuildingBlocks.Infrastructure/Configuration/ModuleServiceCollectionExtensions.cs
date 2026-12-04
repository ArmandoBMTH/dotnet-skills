using System.Reflection;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;

/// <summary>
/// Registrations every module's infrastructure uses.
/// </summary>
public static class ModuleServiceCollectionExtensions
{
    /// <summary>
    /// Registers a module's context on PostgreSQL in its own schema: migrations history in that schema, bounded retries
    /// (entity-framework-core, dotnet-resilience), PostgreSQL 18 and snake_case names.
    /// </summary>
    /// <typeparam name="TDbContext">The module's context.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="connectionStringName">The connection string; modules may share one database or use their own.</param>
    /// <param name="schema">The module's schema.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddModuleDbContext<TDbContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionStringName,
        string schema)
        where TDbContext : DbContext
    {
        string? connectionString = configuration.GetConnectionString(connectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"The connection string '{connectionStringName}' is missing or empty.");
        }

        services.AddDbContext<TDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => ConfigureNpgsql(npgsql, schema))
            .UseSnakeCaseNamingConvention());
        return services;
    }

    /// <summary>
    /// The provider options of every module context, shared by the application and the design-time factories (the
    /// migrations must be generated with exactly the runtime model).
    /// </summary>
    /// <param name="npgsql">The provider options.</param>
    /// <param name="schema">The module's schema.</param>
    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql, string schema)
    {
        ArgumentNullException.ThrowIfNull(npgsql);
        npgsql
            .MigrationsHistoryTable(HistoryRepository.DefaultTableName, schema)
            .SetPostgresVersion(18, 0)
            .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
    }

    /// <summary>
    /// Registers the outbox processor of a module's context, with settings from <paramref name="section"/>.
    /// </summary>
    /// <typeparam name="TDbContext">The module's context, which maps the outbox (<c>AddOutboxAndInbox</c>).</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The module's outbox section, for example <c>Modules:Orders:Outbox</c>.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddModuleOutbox<TDbContext>(this IServiceCollection services, IConfigurationSection section)
        where TDbContext : DbContext
    {
        services.AddOptions<OutboxOptions>(typeof(TDbContext).Name)
            .Bind(section)
            .Validate(options => options.PollingInterval > TimeSpan.Zero && options.BatchSize > 0 && options.MaxAttempts > 0, "Invalid outbox settings.")
            .ValidateOnStart();
        services.AddSingleton<OutboxProcessor<TDbContext>>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxProcessor<TDbContext>>());
        services.AddSingleton<IOutboxProcessor>(provider => provider.GetRequiredService<OutboxProcessor<TDbContext>>());
        return services;
    }

    /// <summary>
    /// Registers every integration event handler of a module's application assembly behind that module's inbox, so each
    /// runs once per event. Handlers stay internal: they are found by reflection.
    /// </summary>
    /// <typeparam name="TDbContext">The consuming module's context, which maps the inbox (<c>AddOutboxAndInbox</c>).</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="applicationAssembly">The module's application assembly.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddInboxHandlers<TDbContext>(this IServiceCollection services, Assembly applicationAssembly)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(applicationAssembly);
        foreach (Type handler in applicationAssembly.DefinedTypes.Where(type => type is { IsAbstract: false, IsInterface: false }))
        {
            foreach (Type contract in handler.GetInterfaces().Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEventHandler<>)))
            {
                Type integrationEvent = contract.GetGenericArguments()[0];
                services.AddScoped(handler);
                services.AddScoped(contract, typeof(InboxHandlerDecorator<,,>).MakeGenericType(integrationEvent, handler, typeof(TDbContext)));
            }
        }

        return services;
    }
}
