using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace MyApp.Data;

/// <summary>
/// Creates <see cref="AppDbContext"/> for the EF Core tools on SQL Server.
/// </summary>
/// <remarks>
/// Copy ONLY the variant for the project's engine. The tools (<c>dotnet ef</c>) and bundles use this factory
/// INSTEAD OF the application host when it exists in the DbContext project or in the startup project. Use it
/// only when the context cannot be built from the host: libraries without a startup project, workers,
/// desktop apps.
/// </remarks>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    /// <inheritdoc/>
    public AppDbContext CreateDbContext(string[] args)
    {
        // The connection string comes from appsettings or environment variables
        // (ConnectionStrings__App), never from code.
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        string? connectionString = configuration.GetConnectionString("App");
        var builder = new DbContextOptionsBuilder<AppDbContext>();

        // Without a connection string NO exception is thrown: `migrations add`, `migrations script` and
        // `migrations bundle` do not connect; `database update` and the bundle receive it with --connection.
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            builder.UseSqlServer(sql => sql.UseCompatibilityLevel(170));
        }
        else
        {
            builder.UseSqlServer(connectionString, sql => sql.UseCompatibilityLevel(170));
        }

        return new AppDbContext(builder.Options);
    }
}
