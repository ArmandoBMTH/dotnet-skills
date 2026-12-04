using System.Data.Common;
using DotNet.Testcontainers.Containers;
using Respawn;

namespace MyApp.Testing.Databases;

/// <summary>
/// Runs the real database engine in a container for integration tests: starts it once, creates the
/// schema once and deletes the data between tests.
/// </summary>
/// <remarks>
/// Use one subclass per application as an xUnit assembly or collection fixture. Starting a container
/// takes seconds and resetting the data takes milliseconds, so the container is shared and the data is
/// reset at the start of each test (never at the end: a failed test leaves its data for inspection).
/// </remarks>
public abstract class DatabaseContainerFixture : IAsyncLifetime
{
    private Respawner? _respawner;

    /// <summary>Gets the connection string of the running container; set by <see cref="InitializeAsync"/>.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>Gets the container, built by the engine-specific subclass.</summary>
    protected abstract IDatabaseContainer Container { get; }

    /// <summary>Starts the container, creates the schema and prepares the data reset.</summary>
    /// <returns>A task that completes when the database is ready.</returns>
    public async ValueTask InitializeAsync()
    {
        await Container.StartAsync();
        ConnectionString = Container.GetConnectionString();
        await CreateSchemaAsync(ConnectionString, CancellationToken.None);

        await using DbConnection connection = CreateConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, CreateRespawnerOptions());
    }

    /// <summary>Deletes the data of every table except the ignored ones, in foreign-key order.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the data is deleted.</returns>
    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        if (_respawner is null)
        {
            throw new InvalidOperationException("The database fixture has not been initialized.");
        }

        await using DbConnection connection = CreateConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await _respawner.ResetAsync(connection);
    }

    /// <summary>Stops and removes the container.</summary>
    /// <returns>A task that completes when the container is removed.</returns>
    public async ValueTask DisposeAsync()
    {
        await Container.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Creates the schema the application expects. Prefer applying the real migrations
    /// (<c>dbContext.Database.MigrateAsync()</c>): the tests then also prove that the migrations work.
    /// </summary>
    /// <param name="connectionString">Connection string of the running container.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the schema exists.</returns>
    protected abstract Task CreateSchemaAsync(string connectionString, CancellationToken cancellationToken);

    /// <summary>Creates an unopened connection of the engine's ADO.NET provider.</summary>
    /// <param name="connectionString">Connection string of the running container.</param>
    /// <returns>The connection.</returns>
    protected abstract DbConnection CreateConnection(string connectionString);

    /// <summary>Gets the reset options: adapter, schemas and tables to keep (migration history, seeded reference data).</summary>
    /// <returns>The options.</returns>
    protected abstract RespawnerOptions CreateRespawnerOptions();
}
