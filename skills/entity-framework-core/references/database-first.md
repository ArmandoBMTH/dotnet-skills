# Database First with reverse engineering (EF Core 10)

The database is the source of truth. The `DbContext` and the entities are **generated** from the
schema with `dotnet ef dbcontext scaffold` and regenerated every time the database changes.

## Contents
- [First scaffold](#first-scaffold)
- [Command options](#command-options)
- [Reproducible scaffold with ef-scaffold.json](#reproducible-scaffold-with-ef-scaffoldjson)
- [Customizing without losing changes](#customizing-without-losing-changes)
- [T4 templates](#t4-templates)
- [What is generated and what is not](#what-is-generated-and-what-is-not)
- [Process when the database changes](#process-when-the-database-changes)
- [EF Core Power Tools](#ef-core-power-tools)

## First scaffold

Requirements: `dotnet-ef` 10.x, the provider package and `Microsoft.EntityFrameworkCore.Design`
in the data project and in the startup project; the connection string in the startup project's
configuration (user-secrets in development).

```bash
dotnet ef dbcontext scaffold "Name=ConnectionStrings:Legacy" Microsoft.EntityFrameworkCore.SqlServer \
  --project src/MyApp.Legacy.Data --startup-project src/MyApp.Api \
  --context LegacyDbContext --context-dir . --output-dir Entities \
  --namespace MyApp.Legacy.Data.Entities --context-namespace MyApp.Legacy.Data \
  --no-onconfiguring --force
```

- `Name=ConnectionStrings:Legacy` avoids writing the connection string on the command line and in code.
- `--no-onconfiguring` avoids the `OnConfiguring` with the embedded connection string (and its
  `#warning`); the context is registered with `AddDbContext` as in Code First.
- Registration: `builder.Services.AddDbContext<LegacyDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Legacy"), sql => sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)));`
  (bounded retries and the compatibility level as in [sqlserver.md](sqlserver.md#registration-and-compatibility-level)).

## Command options

| Option | Short | Effect |
|---|---|---|
| `--context <NAME>` | `-c` | Context name (default: database name + `Context`) |
| `--context-dir <PATH>` | | Context folder |
| `--output-dir <PATH>` | `-o` | Entities folder |
| `--namespace <NS>` | `-n` | Namespace of every generated class |
| `--context-namespace <NS>` | | Namespace of the context only |
| `--schema <SCHEMA>` | | Limits to schemas (repeatable) |
| `--table <TABLE>` | `-t` | Limits to tables (repeatable; `schema.table`) |
| `--data-annotations` | `-d` | Attributes instead of the Fluent API when possible |
| `--use-database-names` | | Keeps the database names (no conversion to PascalCase) |
| `--no-pluralize` | | Disables pluralization of `DbSet` properties and navigations |
| `--no-onconfiguring` | | Does not generate `OnConfiguring` |
| `--force` | `-f` | Overwrites existing files |
| `--framework <TFM>` | | Mandatory in projects with several `TargetFrameworks` (EF 10) |

If the project already scaffolds, **reuse exactly the same options**: changing
`--data-annotations`, `--use-database-names` or `--no-pluralize` rewrites every name and breaks
the code that uses them.

## Reproducible scaffold with ef-scaffold.json

The skill's script stores the options in a versioned file so anyone can regenerate the model
the same way:

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/scaffold.sh --init ef-scaffold.json   # Creates the configuration.
bash ${CLAUDE_SKILL_DIR}/scripts/scaffold.sh ef-scaffold.json --dry-run # Shows the command.
bash ${CLAUDE_SKILL_DIR}/scripts/scaffold.sh ef-scaffold.json           # Regenerates.
```

Format: [../assets/database-first/ef-scaffold.json](../assets/database-first/ef-scaffold.json).
The paths are relative to the file. It always adds `--no-onconfiguring` and `--force`.

## Customizing without losing changes

The scaffold overwrites the files it generates, but **not** hand-written files. Everything it
generates is `partial`:

| Need | Where |
|---|---|
| Additional configuration or configuration that fixes the generated one (filters, conversions, lengths) | `partial void OnModelCreatingPartial(ModelBuilder modelBuilder)` in `<Context>.Partial.cs` |
| Computed properties, methods, interfaces on an entity | `<Entity>.Partial.cs` with `public partial class <Entity>` |
| Changes to **every** entity (style, attributes, collection types) | T4 templates |

Templates: [../assets/database-first/LegacyDbContext.Partial.cs](../assets/database-first/LegacyDbContext.Partial.cs)
and [../assets/database-first/Customer.Partial.cs](../assets/database-first/Customer.Partial.cs).
Put them in their own folder (for example `Partials/`) with the same namespace as the generated code.

Never add properties that correspond to columns in a `partial`: they must come from the database.

## T4 templates

To change how **every** class is generated:

```bash
dotnet new install Microsoft.EntityFrameworkCore.Templates::10.0.15
cd src/MyApp.Legacy.Data
dotnet new ef-templates          # Creates CodeTemplates/EFCore/DbContext.t4 and EntityType.t4.
```

- The scaffold automatically uses the templates in the project's `CodeTemplates/EFCore/`.
- Version the `CodeTemplates` folder. When upgrading EF Core, compare your templates with the new
  ones (`dotnet new update`) and merge the changes.
- `EntityTypeConfiguration.t4` (one configuration class per entity) is optional: `dotnet new
  ef-templates` does not create it; if it is added to the folder, the scaffold uses it.
- Verified: a modified `EntityType.t4` template is applied on the next scaffold.

## What is generated and what is not

| Database object | Scaffold result |
|---|---|
| Table with a primary key | Entity + configuration |
| Table without a primary key | Keyless entity (`HasNoKey()`): read-only |
| View | Keyless entity with `ToView("…")` |
| Simple many-to-many join table | `UsingEntity` without its own class |
| Inheritance, *owned* types, *table splitting* | Not generated |
| Stored procedures and functions | Not generated: map them by hand (`FromSql`, `HasDbFunction`) in a `partial` |
| Concurrency tokens other than `rowversion` (SQL Server) | Not generated |

## Process when the database changes

1. The DBA applies the change (a versioned script in the database repository).
2. Development updates its local database with that script.
3. `bash ${CLAUDE_SKILL_DIR}/scripts/scaffold.sh ef-scaffold.json`.
4. Review the diff: only the classes affected by the schema change should change.
5. Build and adjust the code that uses renamed or removed properties.
6. Never run `dotnet ef migrations add` on this context.

## EF Core Power Tools

A free Visual Studio extension and CLI (`ErikEJ.EFCorePowerTools.Cli`, MIT, version 10.x for
EF Core 10) that offers a UI to choose tables, rename entities and save the configuration in
`efpt.config.json`. If the project already uses it (`efpt.config.json` exists), keep using it
instead of `dotnet ef dbcontext scaffold` so the shape of the generated files does not change.
