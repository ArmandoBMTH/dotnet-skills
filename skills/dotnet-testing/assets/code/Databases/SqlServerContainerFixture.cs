using System.Data.Common;
using DotNet.Testcontainers.Containers;
using Microsoft.Data.SqlClient;
using Respawn;
using Testcontainers.MsSql;

namespace MyApp.Testing.Databases;

/// <summary>SQL Server in a container (Testcontainers.MsSql) with data reset between tests.</summary>
/// <remarks>The image runs the Developer edition under the Microsoft license: for development and tests only.</remarks>
public abstract class SqlServerContainerFixture : DatabaseContainerFixture
{
    /// <summary>The image used by default; pin the same major version as production.</summary>
    public const string DefaultImage = "mcr.microsoft.com/mssql/server:2025-CU9-ubuntu-24.04";

    private readonly MsSqlContainer _container;

    /// <summary>Initializes a new instance of the <see cref="SqlServerContainerFixture"/> class.</summary>
    /// <param name="image">Docker image with an exact tag.</param>
    protected SqlServerContainerFixture(string image = DefaultImage) =>
        _container = new MsSqlBuilder(image).Build();

    /// <inheritdoc/>
    protected override IDatabaseContainer Container => _container;

    /// <inheritdoc/>
    protected override DbConnection CreateConnection(string connectionString) => new SqlConnection(connectionString);

    /// <inheritdoc/>
    protected override RespawnerOptions CreateRespawnerOptions() => new()
    {
        DbAdapter = DbAdapter.SqlServer,
        TablesToIgnore = ["__EFMigrationsHistory"],
    };
}
