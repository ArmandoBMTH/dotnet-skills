using Microsoft.EntityFrameworkCore;
using MyApp.Testing.Databases;

namespace Sample.Bookings.Tests.Integration;

/// <summary>PostgreSQL in Docker with the bookings schema.</summary>
public sealed class BookingsDatabase : PostgreSqlContainerFixture
{
    /// <inheritdoc/>
    protected override async Task CreateSchemaAsync(string connectionString, CancellationToken cancellationToken)
    {
        DbContextOptions<BookingsDbContext> options = new DbContextOptionsBuilder<BookingsDbContext>().UseNpgsql(connectionString).Options;
        await using BookingsDbContext db = new(options);

        // The sample has no migrations. A real project calls MigrateAsync here, so the tests also prove the migrations.
        await db.Database.EnsureCreatedAsync(cancellationToken);
    }
}
