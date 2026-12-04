using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace MyApp.Resilience.Tests;

/// <summary>
/// What the EF Core execution strategies of PostgreSQL and SQL Server do when the server refuses connections or never
/// answers, with the real providers against local sockets (no database server needed).
/// </summary>
public sealed class DatabaseOutageTests
{
    [Fact]
    public async Task PostgreSql_ServerRefusesConnections_QueriesAndSaveChangesAreRetriedButRawSqlIsNot()
    {
        int port = UnresponsiveServer.ClosedPort();
        await using ProbeContext context = PostgreSql($"Host=127.0.0.1;Port={port};Database=probe;Username=probe;Timeout=2;Pooling=false");

        await Assert.ThrowsAsync<RetryLimitExceededException>(() => context.Items.ToListAsync(TestContext.Current.CancellationToken));
        context.Items.Add(new ProbeItem { Name = "a" });
        await Assert.ThrowsAsync<RetryLimitExceededException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        context.ChangeTracker.Clear();
        await Assert.ThrowsAsync<RetryLimitExceededException>(() => context.Items.Where(item => item.Id == 1).ExecuteDeleteAsync(TestContext.Current.CancellationToken));

        // Raw SQL may not be safe to repeat, so EF Core runs it once.
        NpgsqlException raw = await Assert.ThrowsAsync<NpgsqlException>(() => context.Database.ExecuteSqlRawAsync("SELECT 1", TestContext.Current.CancellationToken));
        Assert.True(raw.IsTransient);
    }

    [Fact]
    public async Task PostgreSql_ServerNeverAnswers_EachAttemptWaitsTheConnectTimeout()
    {
        await using UnresponsiveServer server = new();
        await using ProbeContext context = PostgreSql($"Host=127.0.0.1;Port={server.Port};Database=probe;Username=probe;Timeout=1;Pooling=false");
        Stopwatch elapsed = Stopwatch.StartNew();

        await Assert.ThrowsAsync<RetryLimitExceededException>(() => context.Items.ToListAsync(TestContext.Current.CancellationToken));

        // Three attempts (two retries) of one second each, plus the backoff: the connection timeout bounds the wait.
        Assert.InRange(elapsed.Elapsed, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task SqlServer_ServerRefusesConnections_IsNotRetriedUnlessTheErrorNumberIsAdded()
    {
        int port = UnresponsiveServer.ClosedPort();
        string connectionString = $"Server=127.0.0.1,{port};Database=probe;User Id=probe;Connect Timeout=2;Encrypt=false;Pooling=false;ConnectRetryCount=0";

        await using ProbeContext defaults = SqlServer(connectionString, errorNumbersToAdd: null);
        SqlException refused = await Assert.ThrowsAsync<SqlException>(() => defaults.Items.ToListAsync(TestContext.Current.CancellationToken));

        await using ProbeContext extended = SqlServer(connectionString, errorNumbersToAdd: [refused.Number]);
        await Assert.ThrowsAsync<RetryLimitExceededException>(() => extended.Items.ToListAsync(TestContext.Current.CancellationToken));
        Assert.False(refused.IsTransient);
    }

    private static ProbeContext PostgreSql(string connectionString) => new(new DbContextOptionsBuilder<ProbeContext>()
        .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 2, maxRetryDelay: TimeSpan.FromMilliseconds(100), errorCodesToAdd: null))
        .Options);

    private static ProbeContext SqlServer(string connectionString, int[]? errorNumbersToAdd) => new(new DbContextOptionsBuilder<ProbeContext>()
        .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 2, maxRetryDelay: TimeSpan.FromMilliseconds(100), errorNumbersToAdd))
        .Options);

    private sealed class ProbeItem
    {
        public int Id { get; init; }

        public required string Name { get; init; }
    }

    private sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
    {
        public DbSet<ProbeItem> Items => Set<ProbeItem>();
    }
}
