# Configuration, providers and connection strings

## Contents
- [Packages](#packages)
- [Providers and licenses](#providers-and-licenses)
- [The dotnet-ef tool](#the-dotnet-ef-tool)
- [Project structure](#project-structure)
- [Connection strings](#connection-strings)
- [DbContext registration](#dbcontext-registration)
- [Design-time factory](#design-time-factory)

## Packages

| Package | Where | What for |
|---|---|---|
| Provider (`Microsoft.EntityFrameworkCore.SqlServer`, `Npgsql.EntityFrameworkCore.PostgreSQL`, …) | Data project | Database access |
| `Microsoft.EntityFrameworkCore.Design` | Data project **and** startup project | Required by `dotnet ef` (migrations and scaffolding) |
| `Microsoft.EntityFrameworkCore.Templates` | A `dotnet new` template (not a project reference) | T4 scaffolding templates |

Use the same 10.0.x version for every EF Core package (verified: **10.0.15**, December 2026).
With *Central Package Management* declare the versions in `Directory.Packages.props`.
`Microsoft.EntityFrameworkCore.Design` is not deployed: mark it with `PrivateAssets="all"` (the
`dotnet add package` template already does).

## Providers and licenses

Policy: only free, royalty-free dependencies with a permissive license (see the
**csharp-design-patterns** skill, `references/licensing.md`). Status verified on NuGet:

**Primary engines** (the ones this skill prioritizes in examples and verification):

| Database | Package for EF Core 10 | 10.x version | License | Decision |
|---|---|---|---|---|
| SQL Server / Azure SQL | `Microsoft.EntityFrameworkCore.SqlServer` | 10.0.15 | MIT | ✅ Primary ([sqlserver.md](sqlserver.md)) |
| PostgreSQL | `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 | PostgreSQL (permissive) | ✅ Primary ([postgresql.md](postgresql.md)) |
| Naming conventions (`snake_case`) | `EFCore.NamingConventions` | 10.0.1 | Apache-2.0 | ✅ Recommended with PostgreSQL |

**Secondary**:

| Database | Package for EF Core 10 | 10.x version | License | Decision |
|---|---|---|---|---|
| SQLite | `Microsoft.EntityFrameworkCore.Sqlite` | 10.0.15 | MIT | ⚠️ Test-only: fault injection into EF Core's client-side logic (`dotnet-testing`, `dotnet-resilience`); never for applications or data-behavior tests |
| MySQL / MariaDB | `Pomelo.EntityFrameworkCore.MySql` | **Does not exist** (latest 9.0.0, EF Core 9 only) | MIT | ⚠️ Not available for EF 10 |
| MySQL / MariaDB | `Microting.EntityFrameworkCore.MySql` (Pomelo fork) | 10.0.3 | MIT | ✅ Alternative for EF 10 |
| MySQL | `MySql.EntityFrameworkCore` (Oracle) | 10.0.12 | GPL-2.0 with FOSS exception | ❌ Copyleft |
| Oracle | `Oracle.EntityFrameworkCore` | 10.23.x | Oracle Free Distribution, Hosting and Use Terms (free proprietary) | ❌ Proprietary license |

For MySQL with EF Core 10: use the Microting fork (it changes the package name and the provider
name in the scaffold). Do not downgrade to EF Core 9.x to keep Pomelo: everything must stay on .NET 10.

## The dotnet-ef tool

Pin the version in a local manifest (versioned with the repository) so the whole team and CI use
the same one:

```bash
dotnet new tool-manifest                 # Creates dotnet-tools.json (if it does not exist).
dotnet tool install dotnet-ef --version 10.0.15
dotnet tool restore                      # On another machine or in CI.
dotnet ef --version
```

Sample manifest: [../assets/dotnet-tools.json](../assets/dotnet-tools.json). .NET 10 also offers
running without installing (`dotnet tool exec dotnet-ef@10.0.15 -- <args>` or its `dnx`
shortcut), useful for a one-off run, but the manifest is the recommended option for a team.

## Project structure

```
src/
├── MyApp.Data/          ← DbContext, entities, configurations, Migrations/  (--project)
└── MyApp.Api/           ← Program.cs with AddDbContext and appsettings  (--startup-project)
```

- `--project`: where the `DbContext` lives and where migrations or entities are written.
- `--startup-project`: the one the tools build and run to obtain configuration and services
  (usually the API).
- Projects with several `TargetFrameworks`: EF Core 10 requires `--framework <tfm>`.
- On .NET 10, `dotnet new sln` creates the solution in the `.slnx` (XML) format; `dotnet ef`
  works with projects, so the solution format does not affect the commands.
- Use a regular .NET startup project (not MAUI/WinUI) and AnyCPU.

## Connection strings

| Environment | Where | How |
|---|---|---|
| Development | user-secrets | `dotnet user-secrets init` and `dotnet user-secrets set "ConnectionStrings:App" "<connection-string>"` in the startup project |
| CI / servers | Environment variables | `ConnectionStrings__App=<connection-string>` (double underscore) |
| Cloud | Secret store | Azure Key Vault, AWS Secrets Manager… as a configuration provider |
| Versioned `appsettings.json` | Only values without secrets | Local databases without a password (LocalDB or SQL Server with integrated authentication) |

Connection string formats per engine: [SQL Server](sqlserver.md#connection-strings) and [PostgreSQL](postgresql.md#connection-strings).

- Reading: `builder.Configuration.GetConnectionString("App")`.
- Scaffolding: `Name=ConnectionStrings:App` reads the string from the startup project's configuration.
- `TrustServerCertificate=True` only in local development.
- EF Core 10 adds `Application Name` to SQL Server connection strings that do not have it; set it
  yourself to control it (useful for monitoring).
- Use an identity with schema permissions **only** to apply migrations; the application must
  connect with a least-privilege identity.

## DbContext registration

One provider per context. Complete, verified registration for each engine:

- **SQL Server**: `UseSqlServer(cs, sql => sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null).UseCompatibilityLevel(170))`
  or `UseAzureSql(cs)` → [sqlserver.md](sqlserver.md#registration-and-compatibility-level).
- **PostgreSQL**: `UseNpgsql(cs, npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null).SetPostgresVersion(18, 0).MapEnum<T>("…")).UseSnakeCaseNamingConvention()`
  → [postgresql.md](postgresql.md#registration).

The version settings match the production server; the examples assume SQL Server 2025 (level 170) and PostgreSQL 18,
the images `dotnet-testing` pins for integration tests. Change both together.

`EnableRetryOnFailure()` without arguments uses, in both providers, 6 retries with exponential backoff of up to
30 s (verified on EF Core 10.0.15): about 56 s of waiting per failing call. On request paths pass
`maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5)`, as the registrations in
[sqlserver.md](sqlserver.md#registration-and-compatibility-level) and [postgresql.md](postgresql.md#registration)
do (`dotnet-resilience`, databases).

| Variant | When |
|---|---|
| `AddDbContext<T>` (scoped) | The default option in web applications |
| `AddDbContextPool<T>` | High request volume; the context must not keep its own state |
| `AddDbContextFactory<T>` / `AddPooledDbContextFactory<T>` | Blazor Server, workers, parallel work: create and dispose contexts explicitly |

Useful options in development: `EnableSensitiveDataLogging()` and `EnableDetailedErrors()`
(never in production). In EF Core 10 inlined constants are logged as `?` unless
`EnableSensitiveDataLogging` is enabled.

Template: [../assets/code-first/DataServiceCollectionExtensions.cs](../assets/code-first/DataServiceCollectionExtensions.cs).

## Design-time factory

`IDesignTimeDbContextFactory<TContext>` tells the tools how to create the context when they
cannot get it from the host (a data library without a startup project, workers, desktop apps).

- If the factory exists in the context project or in the startup project, **the tools and the
  bundles use it instead of the host**.
- It must not throw if the connection string is missing: `migrations add`, `migrations script`
  and `migrations bundle` do not need to connect, and `database update`/the bundle receive it with
  `--connection`. Verified pattern: `UseSqlServer(sql => …)` / `UseNpgsql(npgsql => …)` without a
  connection string when none is configured.
- It must configure the model **exactly like** `Program.cs` (compatibility level, `MapEnum`,
  `UseSnakeCaseNamingConvention`): migrations are generated with whatever the factory configures.

Templates (copy only the one for the project's engine):
[../assets/code-first/DesignTimeDbContextFactory.SqlServer.cs](../assets/code-first/DesignTimeDbContextFactory.SqlServer.cs) and
[../assets/code-first/DesignTimeDbContextFactory.PostgreSql.cs](../assets/code-first/DesignTimeDbContextFactory.PostgreSql.cs).
