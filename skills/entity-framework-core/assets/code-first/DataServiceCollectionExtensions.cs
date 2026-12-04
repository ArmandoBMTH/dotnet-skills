using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Data;

/// <summary>
/// Registers the data access services of the application.
/// </summary>
/// <remarks>
/// Call <see cref="AddAppData"/> from <c>Program.cs</c> with ONE provider, which must match the design-time
/// factory if the project has one: <c>UseSqlServer</c> with retries on failure and the compatibility level,
/// <c>UseAzureSql</c> (retries included), or <c>UseNpgsql</c> with retries on failure, the server version and
/// the snake_case naming convention. The exact calls are in references/setup-and-connections.md.
/// </remarks>
public static class DataServiceCollectionExtensions
{
    /// <summary>
    /// The name of the connection string in the <c>ConnectionStrings</c> configuration section.
    /// </summary>
    public const string ConnectionStringName = "App";

    /// <summary>
    /// Registers <see cref="AppDbContext"/> with the connection string named <see cref="ConnectionStringName"/>.
    /// </summary>
    /// <remarks>
    /// The provider is passed as a delegate so that the data library does not depend on how the host
    /// obtains its configuration.
    /// </remarks>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The configuration that contains the connection string.</param>
    /// <param name="useProvider">The delegate that configures the database provider with the connection string.</param>
    /// <returns>The same service collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">The connection string is missing.</exception>
    public static IServiceCollection AddAppData(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<DbContextOptionsBuilder, string> useProvider)
    {
        string connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"The connection string '{ConnectionStringName}' is missing.");

        services.AddDbContext<AppDbContext>(options => useProvider(options, connectionString));
        return services;
    }
}
