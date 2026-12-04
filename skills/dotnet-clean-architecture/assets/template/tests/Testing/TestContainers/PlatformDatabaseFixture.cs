using EnterprisePlatform.Testing.Factories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Respawn;

namespace EnterprisePlatform.Testing.TestContainers;

/// <summary>
/// One PostgreSQL container for the whole platform, with the tables of every module in its own schema, and data reset
/// between tests (Respawn, every module schema).
/// </summary>
/// <typeparam name="TEntryPoint">A type of the host assembly, usually <c>Program</c>.</typeparam>
public class PlatformDatabaseFixture<TEntryPoint> : PostgreSqlContainerFixture
    where TEntryPoint : class
{
    private string[] _schemas = [];

    /// <inheritdoc />
    /// <remarks>
    /// Builds the host once to find every module's context and creates their tables. A real project may apply each
    /// module's migrations instead (<c>MigrateAsync</c>), which also proves them.
    /// </remarks>
    protected override async Task CreateSchemaAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using SchemaFactory host = new();
        host.WithSetting("ConnectionStrings:Database", connectionString);
        using IServiceScope scope = host.Services.CreateScope();
        List<string> schemas = [];
        foreach (DbContext db in ModuleContexts(scope.ServiceProvider, host.ContextTypes))
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(cancellationToken);
            schemas.Add(db.Model.GetDefaultSchema() ?? "public");
        }

        _schemas = [.. schemas.Distinct(StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    protected override RespawnerOptions CreateRespawnerOptions() => new()
    {
        DbAdapter = DbAdapter.Postgres,
        SchemasToInclude = _schemas,
        TablesToIgnore = ["__EFMigrationsHistory"],
    };

    private static IEnumerable<DbContext> ModuleContexts(IServiceProvider services, IEnumerable<Type> contextTypes) =>
        contextTypes.Select(type => (DbContext)services.GetRequiredService(type));

    // Builds the host without starting background work, only to resolve the contexts.
    private sealed class SchemaFactory : TestApplicationFactory<TEntryPoint>
    {
        public List<Type> ContextTypes { get; } = [];

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            ContextTypes.AddRange(services
                .Select(descriptor => descriptor.ServiceType)
                .Where(type => type.IsSubclassOf(typeof(DbContext)))
                .Distinct());
            services.RemoveAll<IHostedService>();
        }
    }
}
