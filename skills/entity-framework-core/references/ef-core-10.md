# EF Core 10: new features and breaking changes

EF Core 10 was released in November 2025, is **LTS** (supported until November 10, 2028 according to the EF Core releases page; the .NET 10
runtime itself is supported until November 14, 2028) and
requires the .NET 10 SDK and runtime. EF Core 11 already exists (an STS release): the options
marked "Added in EF Core 11" in the documentation do **not** apply here (see
[cli-reference.md](cli-reference.md#options-that-do-not-exist-in-ef-core-10)).

## Contents
- [Useful new features](#useful-new-features)
- [Breaking changes](#breaking-changes)
  - [Npgsql 10 provider changes (PostgreSQL)](#npgsql-10-provider-changes-postgresql)
- [Checklist when upgrading to EF Core 10](#checklist-when-upgrading-to-ef-core-10)

## Useful new features

| Area | New feature | Impact on Code First / Database First |
|---|---|---|
| Complex types | Optional (`Address?`), structs, JSON mapping with `ComplexProperty(..., c => c.ToJson())`, support in `ExecuteUpdate` | Code First: prefer them over *owned* types for value objects |
| Named filters | `HasQueryFilter("SoftDelete", …)` several times per entity; `IgnoreQueryFilters(["SoftDelete"])` | Both (in Database First, inside `OnModelCreatingPartial`) |
| `ExecuteUpdateAsync` | Accepts a regular lambda (with `if`), not only expression trees; works on JSON properties | Both |
| LINQ | `LeftJoin` and `RightJoin` are translated to SQL | Both |
| Parameterized collections | `Contains` over lists is translated to several parameters (`IN (@ids1, @ids2, …)`) with padding to reuse plans | Both; adjustable with `UseParameterizedCollectionMode` |
| SQL Server 2025 / Azure SQL | The `vector` type (`SqlVector<float>`, `EF.Functions.VectorDistance`) and the native `json` type | Code First: migrations; Database First: generated |
| Named default constraints | `HasDefaultValueSql("GETDATE()", "DF_…")` and `UseNamedDefaultConstraints()` | Code First: the next migration renames **every** default constraint |
| Migrations | Each migration uses its own transaction again (the EF 9 change is reverted) | Code First |
| Security | Inlined constants logged as `?`; an analyzer that warns about string concatenation in `FromSqlRaw` | Both |
| SQLite | `AUTOINCREMENT` can be disabled | Code First |

## Breaking changes

| Change | Impact | Action |
|---|---|---|
| The tools require `--framework` in projects with several `TargetFrameworks` | Medium | Add `--framework net10.0` to the commands (and to `ef-scaffold.json`) |
| SQL Server uses the `json` type by default with `UseAzureSql` or compatibility level ≥ 170 | Low | The first migration alters `nvarchar(max)` JSON columns → `json` (a non-trivial change). To avoid it: `UseCompatibilityLevel(160)` or `HasColumnType("nvarchar(max)")` |
| Parameterized collections with several parameters | Low | With very large lists performance can get worse: measure and adjust per query (`EF.Parameter`, `EF.Constant`) |
| Simplified SQL parameter names (`@__city_0` → `@city`) | Low | Temporary recompilation of execution plans after upgrading |
| Unique column names with the full path for complex types | Low | Review the generated migration; use `HasColumnName` to keep the names |
| `ExecuteUpdateAsync` with a regular lambda | Low | Code that built `Expression<Func<…>>` by hand no longer compiles |
| `Application Name` added to the SQL Server connection string | Low | Set it explicitly if it matters |
| `Microsoft.Data.SqlClient` adds a dependency on `Microsoft.Identity.Client.Broker` | Low | Increases the published size; see the documentation if Entra ID is not used |
| Microsoft.Data.Sqlite and `DateTimeOffset` (assumes/writes UTC) | **High** | Review date data in SQLite; compatibility switch `Microsoft.Data.Sqlite.Pre10TimeZoneHandling` |

### Npgsql 10 provider changes (PostgreSQL)

| Change | Action |
|---|---|
| `array.Contains(x)` is translated to `x = ANY(array)` instead of `@>` | If you relied on the GIN index with `@>`, declare the index with `HasMethod("gin")` |
| `cidr` maps to `System.Net.IPNetwork` (`NpgsqlCidr` is obsolete) | Update properties and networking code |
| `HasComputedColumnSql(...)` without `stored: true` creates a **virtual** column (PostgreSQL 18 only) | On earlier versions, specify `stored: true` |
| `ComplexProperty(...).ToJson()` is the recommended way to map `jsonb` | Migrate gradually from *owned* types with `ToJson` or `[Column(TypeName = "jsonb")]` |

## Checklist when upgrading to EF Core 10

1. Upgrade every EF Core package and `dotnet-ef` to the same 10.0.x.
2. Build and run `dotnet ef migrations has-pending-model-changes`: if EF 10 detects changes
   (complex types, default constraints, `json`), create a migration and **review it**.
3. Multi-target projects: add `--framework`.
4. Review queries with `Contains` over large lists.
5. Database First: re-scaffold and review the diff (`vector`/`json` types on SQL Server 2025).
6. Run the integration tests against a real database.
