# `dotnet ef` reference (EF Core 10)

Every command accepts the common options. Verified with `dotnet-ef` 10.0.15.

## Contents
- [Common options](#common-options)
- [Migrations](#migrations)
- [Database](#database)
- [DbContext](#dbcontext)
- [Options that do not exist in EF Core 10](#options-that-do-not-exist-in-ef-core-10)

## Common options

| Option | Short | Description |
|---|---|---|
| `--project <PATH>` | `-p` | Project of the `DbContext` (where files are written) |
| `--startup-project <PATH>` | `-s` | Project that is built and run to obtain configuration |
| `--context <NAME>` | `-c` | Mandatory when there is more than one `DbContext` |
| `--framework <TFM>` | | Mandatory with several `TargetFrameworks` |
| `--configuration <CONFIG>` | | `Debug` / `Release` |
| `--no-build` | | Does not build (when the build is up to date) |
| `--verbose` | `-v` | Detailed diagnostics |
| `-- <args>` | | Arguments for the application (`-- --environment Production`) |

## Migrations

| Command | Use |
|---|---|
| `dotnet ef migrations add <Name> [--output-dir Migrations] [--namespace NS]` | Create a migration |
| `dotnet ef migrations remove [--force]` | Remove the last one (`--force` also reverts it in the database) |
| `dotnet ef migrations list [--connection C] [--no-connect]` | List them and mark pending ones |
| `dotnet ef migrations has-pending-model-changes` | Fails if the model changed without a migration (CI) |
| `dotnet ef migrations script [FROM] [TO] [--idempotent] [--output file.sql]` | Generate SQL (`FROM` defaults to `0`) |
| `dotnet ef migrations bundle [--self-contained] [--target-runtime RID] [--output PATH] [--force]` | Migrations executable |

Running the bundle: `efbundle [MIGRATION] [--connection C] [--verbose]` (`0` reverts everything).

## Database

| Command | Use |
|---|---|
| `dotnet ef database update [MIGRATION] [--connection C]` | Apply or revert up to a migration (`0` = all) |
| `dotnet ef database drop [--force] [--dry-run]` | Delete the database (development only) |

## DbContext

| Command | Use |
|---|---|
| `dotnet ef dbcontext scaffold <CONNECTION> <PROVIDER> [options]` | Reverse engineering (see [database-first.md](database-first.md#command-options)) |
| `dotnet ef dbcontext list` | Available contexts |
| `dotnet ef dbcontext info` | Provider, database and data source of the context |
| `dotnet ef dbcontext script [--output file.sql]` | Full creation SQL (ignores migrations) |
| `dotnet ef dbcontext optimize [--output-dir D] [--namespace NS]` | Compiled model (faster startup with large models) |

## Options that do not exist in EF Core 10

The current Microsoft documentation already includes EF Core 11 features. **Do not use them** in
projects with EF Core 10:

- `dotnet ef database update --add` (create and apply in one step).
- `dotnet ef migrations remove --connection` and `--offline`.
- `dotnet ef database drop --connection`.
- The `.config/dotnet-ef.json` configuration file.
