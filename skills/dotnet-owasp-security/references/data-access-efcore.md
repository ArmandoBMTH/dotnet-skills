# Data access security with EF Core 10

Complements the **entity-framework-core** skill (connections, migrations, schema) with the
security controls of the data layer. Main engines: SQL Server and PostgreSQL.

## Contents
- [SQL injection](#sql-injection)
- [Data access control](#data-access-control)
- [Excessive exposure and mass assignment](#excessive-exposure-and-mass-assignment)
- [Limits and denial of service](#limits-and-denial-of-service)
- [Sensitive data](#sensitive-data)
- [Logging and errors](#logging-and-errors)
- [Change auditing](#change-auditing)
- [Identities and migrations](#identities-and-migrations)

## SQL injection

| API | Security |
|---|---|
| LINQ | Always parameterized |
| `FromSql($"... {value}")`, `ExecuteSql($"...")`, `SqlQuery<T>($"...")` | **Safe**: the interpolation is turned into parameters |
| `FromSqlRaw("... {0}", value)` | Safe if the values are passed as positional parameters |
| `FromSqlRaw("..." + value)` / `FromSqlRaw($"...{value}")` | **Vulnerable**. EF Core emits **EF1003** on concatenation (verified) |
| Dynamic table/column/sort names | Parameters do not help: use an **allowlist** |

```csharp
public sealed class Product
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public bool IsDeleted { get; set; }
}

public static class ProductQueries
{
    // Safe interpolation: {sku} is sent as a parameter.
    public static async Task<IReadOnlyList<Product>> BySkuRawAsync(DbSet<Product> products, string sku, CancellationToken cancellationToken) =>
        await products.FromSql($"SELECT * FROM products WHERE sku = {sku}").ToListAsync(cancellationToken);

    // Dynamic ordering with a closed list: the client text never reaches the SQL.
    public static IQueryable<Product> ApplySort(IQueryable<Product> query, string? sortBy, bool descending) =>
        (sortBy?.ToLowerInvariant(), descending) switch
        {
            ("name", false) => query.OrderBy(p => p.Name),
            ("name", true) => query.OrderByDescending(p => p.Name),
            ("price", false) => query.OrderBy(p => p.Price),
            ("price", true) => query.OrderByDescending(p => p.Price),
            _ => query.OrderBy(p => p.Id),
        };
}
```

Stored procedures: calling them with parameters does not protect them if **inside** they build
dynamic SQL by concatenation; in SQL Server use `sp_executesql` with parameters, in PostgreSQL
`EXECUTE ... USING`.

## Data access control

Defense in depth for BOLA (API1) and multi-tenancy:

1. **Filter in the query** by tenant/owner (never load first and check afterward).
2. **Named query filter** (EF Core 10) as a safety net.
3. **Row-Level Security in the database** so that neither an application bug nor raw SQL crosses
   tenants ([databases.md](databases.md#row-level-security)).

```csharp
public interface ITenantContext
{
    Guid TenantId { get; }
}

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, ITenantContext tenant) : DbContext(options)
{
    public const string TenantFilter = "Tenant";
    public const string SoftDeleteFilter = "SoftDelete";

    public DbSet<Product> Products => Set<Product>();

    // The filter MUST read a DbContext member: EF turns it into a per-instance parameter.
    // (The model is built only once and reused across all contexts.)
    private Guid CurrentTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(product =>
        {
            product.Property(p => p.Sku).HasMaxLength(50).IsUnicode(false);
            product.Property(p => p.Name).HasMaxLength(200);
            product.Property(p => p.Price).HasPrecision(19, 4);
            product.HasQueryFilter(TenantFilter, p => p.TenantId == CurrentTenantId)
                   .HasQueryFilter(SoftDeleteFilter, p => !p.IsDeleted);
        });
    }
}
```

- `IgnoreQueryFilters()` without arguments removes **all** filters, including the tenant one:
  in EF 10 disable only the one you need: `IgnoreQueryFilters([CatalogDbContext.SoftDeleteFilter])`.
- Entities are **created** with the context's `TenantId`, never with the one the client sends.
- `ExecuteUpdate`/`ExecuteDelete` also honor the filters; raw SQL does not: hence RLS.

## Excessive exposure and mass assignment

- Input: a DTO with only the editable fields; assign property by property (API3, CWE-915).
- Output: projection with `Select` into a DTO; never serialize entities (they expose internal fields,
  relationships and other tenants' data through navigation).

```csharp
public sealed record UpdateProductRequest(string Name, decimal Price);
public sealed record ProductView(Guid Id, string Sku, string Name, decimal Price);

public static class ProductCommands
{
    public static async Task<bool> UpdateAsync(CatalogDbContext dbContext, Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        // Tenant filter applied.
        Product? product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return false;
        }

        // Only what is allowed: TenantId, Sku and IsDeleted are not touched.
        product.Name = request.Name;
        product.Price = request.Price;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public static async Task<IReadOnlyList<ProductView>> ListAsync(CatalogDbContext dbContext, int page, int pageSize, CancellationToken cancellationToken)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(page, 1);
        return await dbContext.Products.AsNoTracking()
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new ProductView(p.Id, p.Sku, p.Name, p.Price))
            .ToListAsync(cancellationToken);
    }
}
```

## Limits and denial of service

| Risk | Control |
|---|---|
| Unbounded listings (CWE-770) | Maximum page size on the server |
| Slow queries | `CommandTimeout` (`UseSqlServer(cs, o => o.CommandTimeout(30))` / `UseNpgsql(cs, o => o.CommandTimeout(30))`) |
| `Contains` with huge lists from the client | Limit the number of elements received |
| Cartesian explosion with many `Include` calls | Projections or `AsSplitQuery()` |
| `LIKE '%x%'` searches on large tables | Minimum term length + an appropriate index |

## Sensitive data

| Need | Solution |
|---|---|
| Display only, no searching (medical notes, documents) | Application-level encryption with Data Protection through a `ValueConverter` |
| Equality search on an encrypted value (email) | An additional column with a **blind index**: HMAC-SHA256 of the normalized value |
| Transparent encryption managed by the database | SQL Server Always Encrypted / TDE; PostgreSQL `pgcrypto` or disk encryption ([databases.md](databases.md)) |
| Minimize | Do not store what you do not need; define retention and deletion |

```csharp
public sealed class ProtectedStringConverter(IDataProtector protector)
    : ValueConverter<string, string>(value => protector.Protect(value), stored => protector.Unprotect(stored));

public static class BlindIndex
{
    // Same normalized value → same index; without the key it cannot be reversed or guessed with tables.
    public static byte[] Compute(ReadOnlySpan<byte> key, string value) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value.Trim().ToLowerInvariant()));
}
```

Encrypted columns cannot be filtered, sorted or indexed by their value: decide which
fields to encrypt based on the queries. Rotate keys with Data Protection (the old ones keep
decrypting).

## Logging and errors

- `EnableSensitiveDataLogging()` and `EnableDetailedErrors()` **only** in development: they log
  parameter values. EF Core 10 redacts inline constants as `?` by default.
- Do not return `DbUpdateException` or provider messages to the client: translate them into generic
  errors (uniqueness violation → 409 without index names) and log the details.

## Change auditing

A `SaveChangesInterceptor` records who changed what and when, without depending on each use case:

```csharp
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; set; }
    string? CreatedBy { get; set; }
    DateTimeOffset? UpdatedAt { get; set; }
    string? UpdatedBy { get; set; }
}

// The same abstractions as dotnet-clean-architecture (BuildingBlocks.Application/Abstractions/Identity).
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    string? Id { get; }
}

public sealed class AuditInterceptor(ICurrentUser currentUser, TimeProvider clock) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            DateTimeOffset now = clock.GetUtcNow();
            foreach (EntityEntry<IAuditable> entry in eventData.Context.ChangeTracker.Entries<IAuditable>())
            {
                if (entry.State == EntityState.Added)
                {
                    entry.Entity.CreatedAt = now;
                    entry.Entity.CreatedBy = currentUser.Id;
                }
                else if (entry.State == EntityState.Modified)
                {
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = currentUser.Id;

                    // Not rewritable.
                    entry.Property(e => e.CreatedAt).IsModified = false;
                    entry.Property(e => e.CreatedBy).IsModified = false;
                }
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}
```

For auditing with legal value, complement it with temporal tables (SQL Server) or an insert-only
audit table, and the engine's native auditing ([databases.md](databases.md#auditing)).

## Identities and migrations

- The application connects with a **least-privilege** identity (read/write data).
- Migrations are applied with **another** identity that has schema permissions, from the pipeline
  (a bundle or a reviewed script), never with the application's identity.
- Connection strings outside the code; no `TrustServerCertificate=True` outside development.
