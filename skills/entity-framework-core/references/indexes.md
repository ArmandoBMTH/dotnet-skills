# Indexes

An index is created for a **specific query** (filter, join, order or uniqueness), not for every
column. Each index speeds up reads and makes writes and storage more expensive.

## Contents
- [From queries to indexes](#from-queries-to-indexes)
- [Indexes EF creates by itself](#indexes-ef-creates-by-itself)
- [Composite indexes: column order](#composite-indexes-column-order)
- [Included (covering) columns](#included-covering-columns)
- [Filtered or partial indexes](#filtered-or-partial-indexes)
- [Descending and ordered indexes](#descending-and-ordered-indexes)
- [Special PostgreSQL index types](#special-postgresql-index-types)
- [SQL Server options](#sql-server-options)
- [Limits and anti-patterns](#limits-and-anti-patterns)
- [Verifying that an index is used](#verifying-that-an-index-is-used)

## From queries to indexes

For each table, list its frequent queries and derive the index:

| Query pattern | Proposed index |
|---|---|
| Lookup by business identifier (SKU, `Series+Number`, email, UUID) | Unique on those columns |
| List by parent ordered by date (`a customer's orders, most recent first`) | `(CustomerId, IssuedAt DESC)` + the list's included columns |
| Filter by a minority status (`pending processing`) | Filtered/partial `WHERE Status = 'Pending'` |
| Date range on a large table | On the date (B-tree; in PostgreSQL consider BRIN if rows are inserted in order) |
| Join by FK | An index on the FK (EF creates it) |
| Partial text search `LIKE '%x%'` | PostgreSQL: `pg_trgm` + GIN; SQL Server: full-text search (outside EF) |
| Multi-tenancy | `TenantId` as the first column of composite and unique indexes |

## Indexes EF creates by itself

- **Primary keys** (in SQL Server, the clustered index).
- **One index per foreign key** (`IX_<Table>_<FK>`), unless another index already starts with
  those columns. PostgreSQL does **not** index FKs by itself; EF does on both engines.
- The unique indexes you declare with `IsUnique()`.

If you declare a composite index that starts with the FK (`(CustomerId, IssuedAt)`), EF no longer
creates the FK's single-column index: do not duplicate it.

**Verified trap**: EF also skips the FK index when the index that starts with it is **filtered**
(for example, a unique `(StoreId, Email) WHERE IsDeleted = 0`). That index does not cover the rows
excluded by the filter, so joins and deletes of the principal cannot fully use it. Declare the FK
index explicitly (`HasIndex(c => c.StoreId)`). `scripts/review-schema.sh` detects it.

## Composite indexes: column order

SQL Server and PostgreSQL rule: first the columns with **equality** in the query, then the
**range or order** column, and among the equality columns, from most to least selective.

```csharp
public sealed class SalesDocument
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CustomerId { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public decimal Total { get; set; }
    public required string Number { get; set; }
    public bool IsDeleted { get; set; }
}

public sealed class SalesDocumentIndexes : IEntityTypeConfiguration<SalesDocument>
{
    public void Configure(EntityTypeBuilder<SalesDocument> builder)
    {
        builder.Property(d => d.Status).HasMaxLength(DbFieldLengths.EnumText).IsUnicode(false);
        builder.Property(d => d.Number).HasMaxLength(DbFieldLengths.DocumentNumber);

        // WHERE TenantId = @t AND CustomerId = @c ORDER BY IssuedAt DESC: the customer's document list.
        builder.HasIndex(d => new { d.TenantId, d.CustomerId, d.IssuedAt })
               .IsDescending(false, false, true)
               .IncludeProperties(d => new { d.Number, d.Total, d.Status })
               .HasDatabaseName("ix_sales_document_customer_recent");

        // Unique document number per company, ignoring deleted rows.
        builder.HasIndex(d => new { d.TenantId, d.Number })
               .IsUnique()
               .HasFilter(SqlFilters.NotDeleted)
               .HasDatabaseName("ux_sales_document_number");
    }
}
```

- PostgreSQL discourages indexes with more than 3 columns except for very specific patterns.
- An `(A, B)` index serves queries by `A` and by `A + B`, not by `B` alone.

## Included (covering) columns

`IncludeProperties(...)` adds columns to the leaf level without being part of the key: the query
is answered from the index alone (without reading the table).

- SQL Server: up to 1023 included columns; they do not count toward the 900/1700-byte limit; do
  not include `(max)` columns unless necessary (a lot of space).
- PostgreSQL 11+: `INCLUDE` on B-tree; useful if most pages are "all-visible" (tables with an
  up-to-date `VACUUM`). Be conservative with wide columns.
- Include only what the list shows, not the whole entity.

## Filtered or partial indexes

They index only the rows that meet a condition: smaller and faster when the query always uses
that condition.

The filter is engine SQL and uses the **real** column names. Centralize it in one class per
project (the project uses a single engine):

```csharp
// [sqlserver]
public static class SqlFilters
{
    public const string NotDeleted = "[IsDeleted] = 0";
    public const string Pending = "[Status] = 'Pending'";
}
```

```csharp
// [postgresql]
public static class SqlFilters
{
    // Names in snake_case.
    public const string NotDeleted = "is_deleted = false";

    public const string Pending = "status = 'Pending'";
}
```

Typical cases: uniqueness that ignores deleted or canceled rows, a pending queue (`Status =
'Pending'`), mostly null columns (`WHERE CanceledAt IS NOT NULL`). The query must include the same
literal condition for the engine to use the index; in SQL Server filters only allow simple
comparisons.

## Descending and ordered indexes

`IsDescending(...)` (EF 7+) defines the order per column. Use it when the query sorts one column
descending and another ascending; if all go in the same direction, the engine can scan an
ascending index backwards.

## Special PostgreSQL index types

| Method | For | Configuration |
|---|---|---|
| B-tree (default) | Equality, ranges, order | `HasIndex(...)` |
| GIN | Arrays, `jsonb`, text with `pg_trgm` | `.HasMethod("gin")` (+ `.HasOperators("gin_trgm_ops")`) |
| BRIN | Huge tables with data inserted in order (logs, dates) | `.HasMethod("brin")` |
| GiST | Ranges, geometry, nearest neighbors | `.HasMethod("gist")` |
| Hash | Equality only | `.HasMethod("hash")` (rarely better than B-tree) |

```csharp
// [postgresql]
public sealed class SalesDocumentPostgreSqlIndexes : IEntityTypeConfiguration<SalesDocument>
{
    public void Configure(EntityTypeBuilder<SalesDocument> builder)
    {
        // Pending queue: a small partial index.
        builder.HasIndex(d => d.IssuedAt)
               .HasFilter(SqlFilters.Pending)
               .HasDatabaseName("ix_sales_document_pending");

        // Create without blocking writes in production (requires a migration without a transaction).
        builder.HasIndex(d => d.CustomerId).IsCreatedConcurrently();
    }
}
```

`IsCreatedConcurrently()` generates `CREATE INDEX CONCURRENTLY`, which cannot run inside a
transaction: review the generated migration.

## SQL Server options

| Option | Use |
|---|---|
| `IsClustered(false)` on the primary key + another clustered index | Only if the primary key is random and there is a better column to cluster on (an increasing date) |
| `IsCreatedOnline()` | Create the index without locking the table (editions that support it) |
| `HasFillFactor(90)` | Tables with many inserts in the middle of the index; reduces page splits |
| `UseIdentityColumn()` on an `int`/`long` key | A narrow, unique, increasing and immutable clustered key: the ideal case according to the index design guide |

## Limits and anti-patterns

| Limit / anti-pattern | SQL Server | PostgreSQL |
|---|---|---|
| Maximum key size | 900 bytes clustered, 1700 nonclustered (`nvarchar` counts 2 bytes per character) | ~1/3 of a page (~2.7 KB) per entry |
| Columns per index | 32 key columns (+ up to 1023 included) | 32 in total, including those in `INCLUDE` |
| Columns that cannot be keys | `nvarchar(max)`, `varchar(max)`, `varbinary(max)`, `json`, `vector`, `xml` | Very large values (use a hash or an expression index) |
| Duplicate indexes or a prefix of another (`(A)` and `(A, B)`) | Remove the shorter one | Same |
| An index on every column "just in case" | Penalizes every `INSERT`/`UPDATE` | Same |
| An index on a low-selectivity column (`bit`, a status with 3 values) | Only as a filtered index or inside a composite | Only as a partial index or in a composite |
| Functions on the column in the `WHERE` (`UPPER(Email)`) | They prevent index use: an indexed computed column | An expression index (`CREATE INDEX ... (lower(email))` via `migrationBuilder.Sql`) |

## Verifying that an index is used

| Engine | How |
|---|---|
| SQL Server | Actual execution plan (SSMS / Azure Data Studio); `sys.dm_db_index_usage_stats` (reads vs writes per index); `sys.dm_db_missing_index_details` as a suggestion, not as truth |
| PostgreSQL | `EXPLAIN (ANALYZE, BUFFERS)`; `pg_stat_user_indexes.idx_scan` to find unused indexes |

From EF Core: `query.ToQueryString()` shows the exact SQL to analyze. The algorithmic cost of
queries is reviewed with the **csharp-algorithm-complexity** skill.
