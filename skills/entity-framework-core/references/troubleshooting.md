# Common errors and solutions

The ones marked with ✔ were reproduced and solved while building this skill (SDK 10.0.404,
`dotnet-ef` 10.0.15).

## Contents
- [Tools](#tools)
- [DbContext creation](#dbcontext-creation)
- [Migrations](#migrations)
- [Bundles](#bundles)
- [Scaffolding](#scaffolding)
- [SQL Server](#sql-server)
- [PostgreSQL](#postgresql)
- [Queries](#queries)
- [Other providers](#other-providers)

## Tools

| Message | Cause | Solution |
|---|---|---|
| `No project was found. Change the current working directory or use the --project option.` ✔ | Wrong project path or the shell did not split the arguments (zsh does not split `$VAR`) | Pass valid paths; in scripts use bash arrays (`P=(--project …)` and `"${P[@]}"`) |
| `Could not execute because the specified command or file was not found` | `dotnet-ef` not installed or the manifest was not restored | `dotnet tool restore` (manifest) or `dotnet tool install dotnet-ef --version 10.0.15` |
| `The Entity Framework tools version 'X' is older than that of the runtime 'Y'` | `dotnet-ef` and the packages on different versions | Align `dotnet-ef` with the package version |
| `The project targets multiple frameworks. Use the --framework option…` | EF 10 change with several `TargetFrameworks` | Add `--framework net10.0` |
| `Your startup project doesn't reference Microsoft.EntityFrameworkCore.Design` | The package is missing from the startup project | `dotnet add <startup> package Microsoft.EntityFrameworkCore.Design --version 10.0.15` (without `--version` NuGet picks 11.x, which supports only `net11.0`, and fails with `NU1202`) |

## DbContext creation

| Message | Cause | Solution |
|---|---|---|
| `Unable to create a 'DbContext' of type '…'` ✔ | The tools could not build the context (a failing host, a missing connection string, a factory that throws) | Run with `--verbose`; check `--startup-project`; if there is an `IDesignTimeDbContextFactory`, it must not throw without a connection string |
| The `--connection` string is ignored ✔ | `IDesignTimeDbContextFactory` throws before `--connection` is applied | In the factory, use the provider without a connection string (`UseSqlServer()`) when none is configured |
| The wrong database is used | The tools use the `Development` environment when there is no `ASPNETCORE_ENVIRONMENT`/`DOTNET_ENVIRONMENT` | Set the variable or use `--connection` |

## Migrations

| Message | Cause | Solution |
|---|---|---|
| `Changes have been made to the model since the last migration. Add a new migration.` ✔ | Model modified without a migration | `dotnet ef migrations add <Name>` |
| `PendingModelChangesWarning` exception when calling `Migrate()` | Same as above, detected at run time (EF 9+) | Create the migration; do not suppress the warning in production |
| `Generating idempotent scripts for migrations is not currently supported for SQLite` ✔ | Provider limitation | Full script (`check-migrations.sh` falls back automatically) |
| Error when wrapping `MigrateAsync` in a transaction | Not supported | Remove the explicit transaction; each migration already uses its own |
| Conflict in `<Context>ModelSnapshot.cs` when merging branches | Two migrations created in parallel | Remove your own, merge and create it again ([code-first.md](code-first.md#teamwork)) |
| A table already exists when applying the first migration | The database was created with `EnsureCreated` or by hand | *Baseline* migration ([choosing-approach.md](choosing-approach.md#switching-from-database-first-to-code-first)) |
| `The ConnectionString property has not been initialized.` when running `migrations remove` ✔ | In EF Core 10, `remove` connects to find out whether the migration was already applied (EF Core 10 has no `--offline` or `--connection` on `remove`) | Configure the connection string (user-secrets / `ConnectionStrings__App`); if the migration was never applied and no database is available, delete its three files and restore the snapshot from source control |
| `migrations script` does not include the migration just created ✔ | `--no-build` was used without building after `migrations add` | Run without `--no-build` or build first |

## Bundles

| Message | Cause | Solution |
|---|---|---|
| `You must install .NET to run this application` / link `aka.ms/dotnet-core-applaunch` ✔ | Framework-dependent bundle without a runtime found (or `DOTNET_ROOT` not set on non-standard installations) | Install the runtime, set `DOTNET_ROOT`, or build with `--self-contained --target-runtime <RID>` |
| `Don't forget to copy appsettings.json alongside your bundle` ✔ | Notice: the bundle reads `appsettings*.json` from its folder | Pass `--connection` instead of copying files with secrets |

## Scaffolding

| Situation | Cause | Solution |
|---|---|---|
| `#warning To protect potentially sensitive information in your connection string…` | Scaffold without `--no-onconfiguring` | Re-scaffold with `--no-onconfiguring` and register with `AddDbContext` |
| Customizations lost after a re-scaffold | Generated files were edited | Move them to `partial` / `OnModelCreatingPartial` / T4 |
| Table generated with `HasNoKey()` ✔ | The table has no primary key | Add the key in the database or treat it as read-only |
| Every name changed | `--use-database-names`, `--no-pluralize` or `--data-annotations` were changed | Use the same options as always (`ef-scaffold.json`) |
| `Name=ConnectionStrings:X` is not found | The connection string is not in the startup project's configuration | Define it with user-secrets in the startup project or pass the right `--startup-project` |

## SQL Server

| Message / symptom | Cause | Solution |
|---|---|---|
| `The configured execution strategy 'SqlServerRetryingExecutionStrategy' does not support user-initiated transactions` | Explicit transaction with `EnableRetryOnFailure` | `dbContext.Database.CreateExecutionStrategy().ExecuteAsync(...)` ([sqlserver.md](sqlserver.md#resiliency-and-transactions)) |
| `A network-related or instance-specific error occurred…` ✔ | Unreachable server, wrong port or instance, firewall | Check `Server=host,port`; in Docker publish port 1433 |
| `The certificate chain was issued by an authority that is not trusted` | `Encrypt` is mandatory by default and the server uses a self-signed certificate | Development: `TrustServerCertificate=True`; production: a valid certificate |
| Fragmented clustered index, slow inserts with a `Guid` key | `Guid.CreateVersion7()` / `Guid.NewGuid()` assigned in code | Let EF generate the sequential GUID ✔ (verified with `SqlGuid`) or use `int`/`long` |
| The migration converts JSON columns from `nvarchar(max)` to `json` | The compatibility level was raised to 170 or `UseAzureSql` is used | Review it; or pin `UseCompatibilityLevel(160)` / `HasColumnType("nvarchar(max)")` |

## PostgreSQL

| Message / symptom | Cause | Solution |
|---|---|---|
| `Cannot write DateTime with Kind=Local/Unspecified to PostgreSQL type 'timestamp with time zone'` | Non-UTC `DateTime` in a `timestamptz` column | Use `TimeProvider.GetUtcNow()` / `DateTime.SpecifyKind(..., DateTimeKind.Utc)`; do not enable legacy mode |
| `Failed to connect to <host>:<port>` ✔ | Unreachable server | Check `Host`, `Port`, `pg_hba.conf` and the firewall |
| Tables in PascalCase despite `UseSnakeCaseNamingConvention` ✔ | An explicit `ToTable("Name")` overrides the convention | Remove `ToTable` or write the name in `snake_case` |
| Adding the `snake_case` convention generates a migration that renames everything ✔ | It changes the names of tables, columns, keys and even the `__EFMigrationsHistory` columns | Only in new projects; in existing ones, keep the current convention |
| `column "Name" does not exist` in hand-written SQL | PascalCase identifiers need quotes in PostgreSQL | Use the quoted `"Name"` or adopt `snake_case` |
| Enum columns skipped after scaffolding | The provider does not know the enum's CLR type | Add the property and `MapEnum` in a `partial` ([postgresql.md](postgresql.md#database-first-on-postgresql)) |

## Queries

| Message | Cause | Solution |
|---|---|---|
| Worse performance in `Contains` with large lists after upgrading | New parameterized collections mode (EF 10) | Measure; `EF.Parameter(list)` in that query |
| A slow statement in the server's statistics cannot be traced to its code | SQL generated by LINQ has no origin | `TagWith("Orders: list pending")` adds a constant comment to the SQL; never a per-request value such as a trace id (each value is a new plan); correlate executions with client spans (`dotnet-opentelemetry`) |

## Other providers

| Message | Cause | Solution |
|---|---|---|
| `NU1608` / `NU1107` with `Pomelo.EntityFrameworkCore.MySql` and EF Core 10 | Pomelo 9.0.0 only supports EF Core 9 | Use `Microting.EntityFrameworkCore.MySql` 10.x (MIT); do not downgrade to EF Core 9 |
