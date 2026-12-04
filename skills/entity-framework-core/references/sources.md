# Sources

Consulted in December 2026. Practical verification with SDK 10.0.404 and `dotnet-ef` 10.0.15:

- **SQL Server** (`Microsoft.EntityFrameworkCore.SqlServer` 10.0.15) and **PostgreSQL**
  (`Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 + `EFCore.NamingConventions` 10.0.1), without a
  server: all the code in the references compiles; migrations, `has-pending-model-changes`,
  idempotent scripts (reviewed SQL: `rowversion`, `SEQUENCE` with a named constraint, temporal
  table, `json` with compatibility 170 / `nvarchar(max)` with 160; native enum, `jsonb`,
  `timestamptz`, `text[]`, GIN index, `snake_case`), bundles that use `--connection`, retry
  defaults (6 / 30 s), GUID ordering with `SqlGuid` and Npgsql UUIDv7.
- **SQLite** with a real database: `database update`, bundles (apply and revert), scaffold,
  re-scaffold with `partial` classes and custom T4 templates.
- **Not verified against real SQL Server or PostgreSQL servers** (applying migrations and live
  scaffolding).

## Skill structure
- [Extend Claude with skills — Claude Code Docs](https://code.claude.com/docs/en/skills)
- [Skill authoring best practices — Claude Docs](https://platform.claude.com/docs/en/agents-and-tools/agent-skills/best-practices)

## Microsoft Learn — EF Core 10
- [What's New in EF Core 10](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew)
- [Breaking changes in EF Core 10](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/breaking-changes)
- [Managing database schemas](https://learn.microsoft.com/en-us/ef/core/managing-schemas/) — choosing between migrations and reverse engineering.
- [Applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying) — scripts, bundles, `Migrate()`, locking and pending changes.
- [Managing migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/managing) — customizing, removing, `has-pending-model-changes`.
- [Data seeding](https://learn.microsoft.com/en-us/ef/core/modeling/data-seeding) — `UseSeeding`/`UseAsyncSeeding` versus `HasData`.
- [Reverse engineering (scaffolding)](https://learn.microsoft.com/en-us/ef/core/managing-schemas/scaffolding/)
- [Custom reverse engineering templates](https://learn.microsoft.com/en-us/ef/core/managing-schemas/scaffolding/templates)
- [EF Core tools reference (.NET CLI)](https://learn.microsoft.com/en-us/ef/core/cli/dotnet)
- [Design-time DbContext creation](https://learn.microsoft.com/en-us/ef/core/cli/dbcontext-creation)
- [Connection strings](https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-strings)
- [DbContext lifetime, configuration, and initialization](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/)
- [Safe storage of app secrets in development](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets)

## .NET 10
- [What's new in the SDK and tooling for .NET 10](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/sdk) — `dotnet tool exec` / `dnx`.
- [dotnet tool exec](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-tool-exec)

## SQL Server (Microsoft Learn)
- [Microsoft SQL Server EF Core provider](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/) — `UseSqlServer`, `UseAzureSql`, compatibility level.
- [SQL Server value generation](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/value-generation)
- [SQL Server temporal tables](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/temporal-tables)
- [Connection resiliency](https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-resiliency) — execution strategy and transactions.
- [Handling concurrency conflicts](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)
- [Microsoft.Data.SqlClient: encryption and certificate validation](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation)
- [Microsoft.Data.SqlClient: connection string syntax](https://learn.microsoft.com/en-us/sql/connect/ado-net/connection-string-syntax)

## PostgreSQL (Npgsql)
- [Npgsql Entity Framework Core provider](https://www.npgsql.org/efcore/)
- [Npgsql EF Core 10.0 release notes](https://www.npgsql.org/efcore/release-notes/10.0.html)
- [Npgsql: configuration (other)](https://www.npgsql.org/efcore/misc/other.html) — `UseNpgsql`, `MapEnum`, `ConfigureDataSource`, retries.
- [Npgsql: date and time handling](https://www.npgsql.org/doc/types/datetime.html) and [Npgsql 6.0 release notes](https://www.npgsql.org/doc/release-notes/6.0.html)
- [Npgsql: JSON mapping](https://www.npgsql.org/efcore/mapping/json.html)
- [Npgsql: enum mapping](https://www.npgsql.org/efcore/mapping/enum.html)
- [Npgsql: concurrency tokens (xmin)](https://www.npgsql.org/efcore/modeling/concurrency.html)
- [Npgsql: generated properties](https://www.npgsql.org/efcore/modeling/generated-properties.html)
- [Npgsql: collations and case sensitivity](https://www.npgsql.org/efcore/misc/collations-and-case-sensitivity.html)

## Schema design: data standards
- [RFC 5321 §4.5.3.1](https://www.rfc-editor.org/rfc/rfc5321#section-4.5.3.1) and [RFC 3696, erratum 1690](https://www.rfc-editor.org/errata/eid1690) — email: local part 64, domain 255, address 254.
- [ITU-T E.164](https://www.itu.int/rec/T-REC-E.164) — telephone numbering plan (15 digits according to [Wikipedia: E.164](https://en.wikipedia.org/wiki/E.164), which cites the standard).

## Schema design: engine limits
- [SQL Server maximum capacity specifications](https://learn.microsoft.com/en-us/sql/sql-server/maximum-capacity-specifications-for-sql-server) — index key 900/1700 bytes, 32 columns, 8,060 bytes per row.
- [SQL Server index architecture and design guide](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-index-design-guide) — column order, included columns, filtered indexes, clustered key, non-indexable `(max)` types.
- [nchar and nvarchar](https://learn.microsoft.com/en-us/sql/t-sql/data-types/nchar-and-nvarchar-transact-sql) and [char and varchar](https://learn.microsoft.com/en-us/sql/t-sql/data-types/char-and-varchar-transact-sql) — storage, UTF-8 since SQL Server 2019.
- [decimal and numeric](https://learn.microsoft.com/en-us/sql/t-sql/data-types/decimal-and-numeric-transact-sql) — bytes per precision.
- [datetime2](https://learn.microsoft.com/en-us/sql/t-sql/data-types/datetime2-transact-sql) and [datetimeoffset](https://learn.microsoft.com/en-us/sql/t-sql/data-types/datetimeoffset-transact-sql)
- [PostgreSQL: character types](https://www.postgresql.org/docs/current/datatype-character.html) — no performance difference between `text` and `varchar(n)`.
- [PostgreSQL: numeric types](https://www.postgresql.org/docs/current/datatype-numeric.html) and [money](https://www.postgresql.org/docs/current/datatype-money.html)
- [PostgreSQL: multicolumn](https://www.postgresql.org/docs/current/indexes-multicolumn.html), [partial](https://www.postgresql.org/docs/current/indexes-partial.html), [index-only scans / INCLUDE](https://www.postgresql.org/docs/current/indexes-index-only-scans.html), [index types](https://www.postgresql.org/docs/current/indexes-types.html), [B-tree](https://www.postgresql.org/docs/current/btree.html)
- [PostgreSQL: constraints](https://www.postgresql.org/docs/current/ddl-constraints.html) — FKs are not indexed automatically; `NULLS NOT DISTINCT`.
- [PostgreSQL: limits](https://www.postgresql.org/docs/current/limits.html) — 63-byte identifiers, 32 columns per index.

## Community and other providers
- [Pomelo.EntityFrameworkCore.MySql on NuGet](https://www.nuget.org/packages/Pomelo.EntityFrameworkCore.MySql) — latest version 9.0.0 (no EF Core 10).
- [Fix: NU1608 / NU1107 version conflict between Pomelo and EF Core 10](https://startdebugging.net/2026/10/fix-nu1608-nu1107-version-conflict-pomelo-entityframeworkcore-mysql-ef-core-10/)
- [Microting.EntityFrameworkCore.MySql on NuGet](https://www.nuget.org/packages/Microting.EntityFrameworkCore.MySql) — an MIT fork with EF Core 10 support.
- [EF Core Power Tools](https://github.com/ErikEJ/EFCorePowerTools) — a free (MIT) reverse engineering tool.
- [EFCore.NamingConventions](https://github.com/efcore/EFCore.NamingConventions) — `snake_case` conventions (Apache-2.0).
- Licenses verified in the nuget.org API and in each package's license files
  (SqlServer, Sqlite, Npgsql, Pomelo, Microting, MySql.EntityFrameworkCore, Oracle.EntityFrameworkCore).
