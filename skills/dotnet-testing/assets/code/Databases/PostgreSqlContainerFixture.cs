using System.Data.Common;
using DotNet.Testcontainers.Containers;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

namespace MyApp.Testing.Databases;

/// <summary>PostgreSQL in a container (Testcontainers.PostgreSql) with data reset between tests.</summary>
public abstract class PostgreSqlContainerFixture : DatabaseContainerFixture
{
    /// <summary>The image used by default; pin the same major version as production.</summary>
    public const string DefaultImage = "postgres:18.7-alpine";

    private readonly PostgreSqlContainer _container;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlContainerFixture"/> class.</summary>
    /// <param name="image">Docker image with an exact tag.</param>
    protected PostgreSqlContainerFixture(string image = DefaultImage) =>
        _container = new PostgreSqlBuilder(image).Build();

    /// <inheritdoc/>
    protected override IDatabaseContainer Container => _container;

    /// <inheritdoc/>
    protected override DbConnection CreateConnection(string connectionString) => new NpgsqlConnection(connectionString);

    /// <inheritdoc/>
    protected override RespawnerOptions CreateRespawnerOptions() => new()
    {
        DbAdapter = DbAdapter.Postgres,
        SchemasToInclude = ["public"],
        TablesToIgnore = ["__EFMigrationsHistory"],
    };
}
