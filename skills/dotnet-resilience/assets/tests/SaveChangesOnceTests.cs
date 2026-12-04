using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using MyApp.Resilience.Data;

namespace MyApp.Resilience.Tests;

/// <summary>
/// A connection lost while committing leaves the outcome unknown. A plain retry applies the changes twice;
/// <c>SaveChangesOnceAsync</c> verifies the commit and applies them once. SQLite stands in for the server, with a
/// retrying execution strategy and an interceptor that fails right after a real commit.
/// </summary>
public sealed class SaveChangesOnceTests : IDisposable
{
    private readonly string _databaseName = $"once-{Guid.NewGuid():N}";
    private readonly SqliteConnection _keepAlive;
    private readonly LoseCommitAcknowledgment _commitFault = new();
    private readonly CompetingDelivery _competingDelivery = new();

    public SaveChangesOnceTests()
    {
        // A shared in-memory database lives while one connection to it is open.
        _keepAlive = new SqliteConnection(ConnectionString);
        _keepAlive.Open();
        using LedgerContext context = CreateContext();
        context.Database.EnsureCreated();
    }

    private string ConnectionString => $"Data Source={_databaseName};Mode=Memory;Cache=Shared";

    [Fact]
    public async Task PlainRetry_CommitAcknowledgmentLost_AppliesTheChangesTwice()
    {
        _commitFault.Arm();
        await using LedgerContext context = CreateContext();
        IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using LedgerContext attempt = CreateContext();
            await using IDbContextTransaction transaction = await attempt.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            attempt.Entries.Add(new LedgerEntry { Description = "Payment received" });
            await attempt.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        });

        Assert.Equal(2, await CountEntriesAsync());
    }

    [Fact]
    public async Task SaveChangesOnce_CommitAcknowledgmentLost_VerifiesTheCommitAndAppliesItOnce()
    {
        _commitFault.Arm();
        await using LedgerContext context = CreateContext();
        context.Entries.Add(new LedgerEntry { Description = "Payment received" });

        bool saved = await context.SaveChangesOnceAsync("record-payment", "payment-1", TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.True(saved);
        Assert.True(_commitFault.Fired);
        Assert.Equal(1, await CountEntriesAsync());
        Assert.Equal(EntityState.Unchanged, context.ChangeTracker.Entries().First().State);
    }

    [Fact]
    public async Task SaveChangesOnce_SameOperationAgain_ReturnsFalseAndSavesNothing()
    {
        await using (LedgerContext first = CreateContext())
        {
            first.Entries.Add(new LedgerEntry { Description = "Payment received" });
            Assert.True(await first.SaveChangesOnceAsync("record-payment", "payment-1", TimeProvider.System, TestContext.Current.CancellationToken));
        }

        await using LedgerContext redelivery = CreateContext();
        redelivery.Entries.Add(new LedgerEntry { Description = "Payment received" });
        bool saved = await redelivery.SaveChangesOnceAsync("record-payment", "payment-1", TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.False(saved);
        Assert.Empty(redelivery.ChangeTracker.Entries());
        Assert.Equal(1, await CountEntriesAsync());
    }

    [Fact]
    public async Task SaveChangesOnce_ConcurrentDeliveryCommitsFirst_ReturnsFalse()
    {
        await using LedgerContext context = CreateContext();
        context.Entries.Add(new LedgerEntry { Description = "Payment received" });
        _competingDelivery.Arm(ConnectionString, "record-payment", "payment-1");

        bool saved = await context.SaveChangesOnceAsync("record-payment", "payment-1", TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.False(saved);
        Assert.Equal(0, await CountEntriesAsync());
    }

    [Fact]
    public async Task SaveChangesOnce_SameKeyInAnotherScope_IsAnotherOperation()
    {
        await using LedgerContext context = CreateContext();
        context.Entries.Add(new LedgerEntry { Description = "Payment received" });
        await context.SaveChangesOnceAsync("record-payment", "42", TimeProvider.System, TestContext.Current.CancellationToken);
        context.Entries.Add(new LedgerEntry { Description = "Refund issued" });

        Assert.True(await context.SaveChangesOnceAsync("record-refund", "42", TimeProvider.System, TestContext.Current.CancellationToken));
        Assert.Equal(2, await CountEntriesAsync());
    }

    public void Dispose() => _keepAlive.Dispose();

    private LedgerContext CreateContext() => new(new DbContextOptionsBuilder<LedgerContext>()
        .UseSqlite(ConnectionString, sqlite => sqlite.ExecutionStrategy(dependencies => new RetryOnLostConnection(dependencies)))
        .AddInterceptors(_commitFault, _competingDelivery)
        .Options);

    private async Task<int> CountEntriesAsync()
    {
        await using LedgerContext context = CreateContext();
        return await context.Entries.CountAsync(TestContext.Current.CancellationToken);
    }

    private sealed class LedgerEntry
    {
        public int Id { get; init; }

        public required string Description { get; init; }
    }

    private sealed class LedgerContext(DbContextOptions<LedgerContext> options) : DbContext(options)
    {
        public DbSet<LedgerEntry> Entries => Set<LedgerEntry>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddProcessedOperations();
    }

    private sealed class ConnectionLostException() : DbException("Simulated: the connection was lost while committing.");

    // Retries like a provider's strategy does after a transient error.
    private sealed class RetryOnLostConnection(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 3, maxRetryDelay: TimeSpan.FromMilliseconds(10))
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is ConnectionLostException;
    }

    // The commit reaches the database, then the client sees a failure: the outcome looks unknown.
    private sealed class LoseCommitAcknowledgment : DbTransactionInterceptor
    {
        private int _armed;

        public bool Fired { get; private set; }

        public void Arm() => Volatile.Write(ref _armed, 1);

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 1)
            {
                Fired = true;
                throw new ConnectionLostException();
            }

            return Task.CompletedTask;
        }
    }

    // Another instance applies the same operation between this one's check and its transaction.
    private sealed class CompetingDelivery : DbTransactionInterceptor
    {
        private (string ConnectionString, string Scope, string Key)? _pending;

        public void Arm(string connectionString, string scope, string key) => _pending = (connectionString, scope, key);

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            if (_pending is { } pending)
            {
                _pending = null;
                await using SqliteConnection other = new(pending.ConnectionString);
                await other.OpenAsync(cancellationToken);
                await using SqliteCommand insert = other.CreateCommand();
                insert.CommandText = "INSERT INTO ProcessedOperations (Scope, Key, ProcessedAt) VALUES ($scope, $key, $at)";
                insert.Parameters.AddWithValue("$scope", pending.Scope);
                insert.Parameters.AddWithValue("$key", pending.Key);
                // audit-tests: ignore TS005 (the competing row only needs some timestamp).
                insert.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }
}
