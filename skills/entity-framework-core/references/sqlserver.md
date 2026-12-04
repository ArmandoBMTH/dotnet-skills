# SQL Server and Azure SQL with EF Core 10

Provider: `Microsoft.EntityFrameworkCore.SqlServer` 10.0.x (MIT), on top of `Microsoft.Data.SqlClient`.
It supports SQL Server 2019 and later, Azure SQL Database and Azure Synapse.

## Contents
- [Connection strings](#connection-strings)
- [Registration and compatibility level](#registration-and-compatibility-level)
- [Resiliency and transactions](#resiliency-and-transactions)
- [Keys and value generation](#keys-and-value-generation)
- [Concurrency with rowversion](#concurrency-with-rowversion)
- [Sequences for consecutive numbers](#sequences-for-consecutive-numbers)
- [Temporal tables (history)](#temporal-tables-history)
- [JSON and new types](#json-and-new-types)
- [Migrations on SQL Server](#migrations-on-sql-server)
- [Database First on SQL Server](#database-first-on-sql-server)

## Connection strings

| Scenario | Connection string (no secrets in the repository) |
|---|---|
| Local development (Docker / instance) | `Server=localhost,1433;Database=MyApp;User Id=sa;Password=<user-secrets>;TrustServerCertificate=True` |
| Windows with integrated authentication | `Server=.;Database=MyApp;Integrated Security=True;TrustServerCertificate=True` |
| LocalDB (Windows only) | `Server=(localdb)\MSSQLLocalDB;Database=MyApp;Integrated Security=True` |
| Production server | `Server=sql.example.internal;Database=MyApp;User Id=app_user;Password=<secret>;Encrypt=True;Application Name=MyApp.Api` |
| Azure SQL with a managed identity | `Server=tcp:<server>.database.windows.net,1433;Database=MyApp;Authentication=Active Directory Managed Identity;Encrypt=True` |

- `Microsoft.Data.SqlClient` encrypts by default (`Encrypt=Mandatory`) and validates the
  certificate (`TrustServerCertificate=False`). `TrustServerCertificate=True` only in local development.
- `Encrypt=Strict` (TDS 8.0) requires SQL Server 2022+ or Azure SQL.
- `Active Directory Default` is for development; in production use `Active Directory Managed Identity`.
- Set `Application Name`: EF Core 10 adds it if it is missing, and it identifies the app on the server.
- *Pooling* is enabled by default (`Max Pool Size=100`).

## Registration and compatibility level

```csharp
public static class SqlServerRegistration
{
    public static IServiceCollection AddMyAppSqlServer(this IServiceCollection services, IConfiguration configuration)
    {
        string connectionString = configuration.GetConnectionString("App")
            ?? throw new InvalidOperationException("ConnectionStrings:App is missing.");

        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString, sql => sql
            // Retries on transient errors, bounded for request paths (the defaults wait about 56 s per failing call).
            .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)
            // Same as the actual database level (2025 = 170, 2022 = 160).
            .UseCompatibilityLevel(170)));
        return services;
    }

    // Azure SQL: resiliency is enabled and the default level enables the json type.
    public static IServiceCollection AddMyAppAzureSql(this IServiceCollection services, IConfiguration configuration) =>
        services.AddDbContext<AppDbContext>(options =>
            options.UseAzureSql(configuration.GetConnectionString("App")));
}
```

| Version | Level | Notes |
|---|---|---|
| SQL Server 2019 | 150 | The `UseSqlServer` default in EF Core 10 |
| SQL Server 2022 | 160 | |
| SQL Server 2025 / Azure SQL | 170 | Enables the `json` type by default (see [JSON](#json-and-new-types)) |

`UseCompatibilityLevel` only changes the SQL EF generates, not the database. Set it explicitly to
the actual level. The examples assume SQL Server 2025 (170), the version the `dotnet-testing` container fixture pins;
on SQL Server 2022 use 160 in the registration, the design-time factory and the test image alike.

## Resiliency and transactions

`EnableRetryOnFailure()` uses **6 retries** by default with exponential backoff of up to
**30 seconds** (verified on EF Core 10.0.15), about 56 s of waiting in total: pass a lower
`maxRetryCount` and `maxRetryDelay` on request paths. Connection refused (10061) and timeouts (-2) are
not in the transient list; raw SQL (`ExecuteSql*`) is not retried (`dotnet-resilience`, databases).
With the retry strategy enabled, a user-initiated transaction must run inside the strategy:

```csharp
public static class ResilientTransactions
{
    public static async Task TransferAsync(AppDbContext dbContext, Func<Task> work, CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async token =>
        {
            await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(token);

            // Several operations + SaveChangesAsync. The delegate runs again after a transient failure: work must
            // start from a clean state (clear or reload tracked entities, or use a new context per attempt).
            await work();
            await transaction.CommitAsync(token);
        }, cancellationToken);
    }
}
```

Without this pattern EF throws `InvalidOperationException` ("does not support user-initiated
transactions"). Retries buffer each query's result in memory: be careful with huge queries.

## Keys and value generation

| Key type | Recommendation on SQL Server |
|---|---|
| `int` / `long` | `IDENTITY` by convention; the most compact option |
| `Guid` | **Let EF generate it** (do not assign the value in the constructor): EF uses a sequential generator optimized for SQL Server's `uniqueidentifier` ordering |
| Consecutive business numbers (orders, tickets, documents) | A `SEQUENCE` (see below), not the primary key |

**Important**: `Guid.CreateVersion7()` is **not** sequential on SQL Server. SQL Server orders
`uniqueidentifier` starting from the last 6 bytes, which are random in a UUIDv7; as the clustered
index key it causes fragmentation. Verified by comparing with `SqlGuid`: EF's GUIDs come out
ordered and UUIDv7 values do not. In PostgreSQL, by contrast, UUIDv7 is the recommended option.

When the domain must assign the key itself (DDD aggregates that raise events with their id before saving, as in
`dotnet-clean-architecture`), keep the GUID as a **non-clustered** primary key and cluster on another ever-increasing
column:

```csharp
builder.HasKey(order => order.Id).IsClustered(false);
builder.Property<long>("ClusterId").UseIdentityColumn();
builder.HasIndex("ClusterId").IsUnique().IsClustered();
```

```csharp
public sealed class Supplier
{
    // No initializer: EF generates a sequential GUID for SQL Server.
    public Guid Id { get; set; }

    public required string Name { get; set; }
}
```

## Concurrency with rowversion

```csharp
public sealed class PaymentOrder
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class PaymentOrderConfiguration : IEntityTypeConfiguration<PaymentOrder>
{
    public void Configure(EntityTypeBuilder<PaymentOrder> builder)
    {
        // The rowversion column is assigned by SQL Server.
        builder.Property(p => p.RowVersion).IsRowVersion();
    }
}
```

If another process modified the row, `SaveChangesAsync` throws `DbUpdateConcurrencyException`;
resolve it by reloading values (`entry.GetDatabaseValuesAsync()`) or by informing the user.

## Sequences for consecutive numbers

Consecutive business numbers must not depend on `IDENTITY` (it can skip values after restarts)
or on `MAX()+1` (race conditions):

```csharp
public sealed class NumberedDocument
{
    public int Id { get; set; }
    public long SequenceNumber { get; set; }
    public required string Series { get; set; }
}

public sealed class NumberedDocumentConfiguration : IEntityTypeConfiguration<NumberedDocument>
{
    public void Configure(EntityTypeBuilder<NumberedDocument> builder)
    {
        builder.Property(d => d.Series).HasMaxLength(DbFieldLengths.DocumentNumber);
        builder.Property(d => d.SequenceNumber).HasDefaultValueSql("NEXT VALUE FOR sales.DocumentNumbers", "DF_NumberedDocument_SequenceNumber");
        builder.HasIndex(d => new { d.Series, d.SequenceNumber }).IsUnique();
    }
}

public static class SequenceModel
{
    public static void Configure(ModelBuilder modelBuilder) =>
        modelBuilder.HasSequence<long>("DocumentNumbers", "sales").StartsAt(1).IncrementsBy(1);
}
```

Call `SequenceModel.Configure(modelBuilder)` from `OnModelCreating`. Sequences can leave gaps if a
transaction rolls back; if a legal or accounting rule requires gapless numbering, use a control
table locked per series.

## Temporal tables (history)

Useful for auditing (who had which value and when) without additional code:

```csharp
public sealed class PriceList
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
}

public sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder) =>
        builder.ToTable("PriceLists", table => table.IsTemporal(temporal =>
        {
            temporal.HasPeriodStart("ValidFrom");
            temporal.HasPeriodEnd("ValidTo");
            temporal.UseHistoryTable("PriceListsHistory");
        }));
}

public static class PriceListHistory
{
    public static Task<PriceList?> AsOfAsync(AppDbContext dbContext, int id, DateTime utcMoment, CancellationToken cancellationToken) =>
        dbContext.Set<PriceList>().TemporalAsOf(utcMoment).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
}
```

Operators: `TemporalAsOf`, `TemporalAll`, `TemporalFromTo`, `TemporalBetween`,
`TemporalContainedIn` (no change tracking). The periods are in UTC. Migrations create temporal
tables and convert existing tables.

## JSON and new types

```csharp
public sealed class Address
{
    public required string Street { get; set; }
    public required string City { get; set; }
    public string? PostalCode { get; set; }
}

public sealed class Branch
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required Address Address { get; set; }
}

public sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder) =>
        // JSON column.
        builder.ComplexProperty(b => b.Address, address => address.ToJson());
}
```

- Compatibility level < 170: an `nvarchar(max)` column. Level ≥ 170 or `UseAzureSql`: the native
  `json` type (when the level is raised, the next migration converts the existing columns; review it).
- SQL Server 2025 / Azure SQL: `SqlVector<float>` with `[Column(TypeName = "vector(1536)")]` and
  `EF.Functions.VectorDistance` for similarity searches.

## Migrations on SQL Server

- Idempotent scripts are supported: `dotnet ef migrations script --idempotent`.
- Each migration uses its own transaction. Operations that do not allow one (for example
  `ALTER DATABASE`, `ONLINE` indexes in some editions): `migrationBuilder.Sql(..., suppressTransaction: true)`.
- EF Core 10 allows naming default constraints (`HasDefaultValueSql(sql, "DF_…")`); if you enable
  `UseNamedDefaultConstraints()` in a project with migrations, the next one renames all of them.
- Default schema: `modelBuilder.HasDefaultSchema("sales")` from the first migration.
- Apply migrations with an identity that has `db_ddladmin` permissions; the application uses one
  with `db_datareader`/`db_datawriter`.

## Database First on SQL Server

```bash
dotnet ef dbcontext scaffold "Name=ConnectionStrings:Legacy" Microsoft.EntityFrameworkCore.SqlServer \
  --schema dbo --schema sales --no-onconfiguring --force [...]
```

- `rowversion` is generated as a concurrency token; other tokens are not.
- Stored procedures: call them with `FromSql($"EXEC sales.GetStatement {customerId}")` (safe
  interpolation that generates parameters) in a method of a `partial` file.
- Tables without a primary key and views are generated as keyless entities (`HasNoKey()`).
