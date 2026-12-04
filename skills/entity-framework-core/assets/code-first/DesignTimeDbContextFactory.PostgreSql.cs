using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace MyApp.Data;

/// <summary>
/// Creates <see cref="AppDbContext"/> for the EF Core tools on PostgreSQL (Npgsql and EFCore.NamingConventions).
/// </summary>
/// <remarks>
/// Copy ONLY the variant for the project's engine. The tools (<c>dotnet ef</c>) and bundles use this factory
/// INSTEAD OF the application host. It must configure the model EXACTLY like <c>Program.cs</c> (MapEnum,
/// naming convention, version): if they differ, the migrations will not match what the application expects.
/// </remarks>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    /// <inheritdoc/>
    public AppDbContext CreateDbContext(string[] args)
    {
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
            builder.UseNpgsql(ConfigureNpgsql);
        }
        else
        {
            builder.UseNpgsql(connectionString, ConfigureNpgsql);
        }

        builder.UseSnakeCaseNamingConvention();
        return new AppDbContext(builder.Options);

        // Same options as in Program.cs (add MapEnum<T>(...) here if the model uses native enums).
        static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.SetPostgresVersion(18, 0);
    }
}
