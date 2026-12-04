# Testing and enforcement

## Contents

- [Test projects](#test-projects)
- [Architecture tests](#architecture-tests)
- [Functional tests of the platform](#functional-tests-of-the-platform)
- [Contract tests](#contract-tests)
- [The audit script](#the-audit-script)
- [Verified behavior](#verified-behavior)

## Test projects

Every test follows `dotnet-testing`: a test exists because a defect would be costly, not for coverage; names are
`Method_Scenario_ExpectedBehavior`.

| Project | Level | Docker | Covers |
|---|---|---|---|
| `tests/SharedKernel/SharedKernel.UnitTests` | Unit | No | Entity and value object equality, enumerations, rule checks |
| `tests/BuildingBlocks/Application.UnitTests` | Unit | No | The pipeline: behavior order, fail-closed authorization, accumulated validation, idempotency, transactions |
| `tests/BuildingBlocks/Infrastructure.IntegrationTests` | Integration | Yes | Outbox in the same transaction, publication, inbox against double delivery, failure bookkeeping |
| `tests/Modules/<M>/<M>.Domain.UnitTests` | Unit | No | Aggregate rules and events |
| `tests/Modules/<M>/<M>.Application.UnitTests` | Unit | No | Handler logic with fakes at the boundaries (repositories, other modules' public APIs) |
| `tests/Modules/<M>/<M>.Infrastructure.IntegrationTests` | Integration | Yes | Mappings, repositories and readers that hold real queries |
| `tests/Modules/<M>/<M>.Presentation.FunctionalTests` | Functional | Yes | The host over HTTP: permissions, validation, Problem Details, journeys across modules |
| `tests/Modules/<M>/<M>.ContractTests` | Contract | No | The stored shape of each integration event version and the OpenAPI export |
| `tests/Modules/<M>/<M>.ArchitectureTests` | Architecture | No | Rules specific to that module |
| `tests/Architecture` | Architecture | No | The rules of every module and layer |
| `tests/EndToEnd` | End to end | Yes | A few critical journeys in a browser (Playwright, `dotnet-testing`) |
| `tests/Testing` | Support | — | Kit of `dotnet-testing` (`Factories` = Web, `TestContainers` = Databases, `Fixtures` = Http) plus `PlatformApplicationFactory` and `PlatformDatabaseFixture` |

Create a module's test project when its first valuable test exists; `add-module.sh` creates none (a test project
without tests fails `dotnet test`, exit code 8 of Microsoft.Testing.Platform).

## Architecture tests

`tests/Architecture` loads every production assembly next to the test (all are referenced by its project, `add-module.sh`
adds each module's) and classifies them by name (`{Prefix}.Modules.{Module}.{Layer}`). Rules:

| Test | Rule |
|---|---|
| `DependencyTests` | Naming convention; the SharedKernel references nothing; building blocks only lower blocks; each module layer only what its layer allows; other modules only through `Contracts` and never from the domain; the host only through `Module` projects |
| `LayerIsolationTests` | Domain and SharedKernel use the base library only; application and contracts no EF Core, ASP.NET Core, drivers or brokers; presentation no data access |
| `ModuleBoundaryTests` | Handlers, event handlers and endpoints are not visible outside the module (nested types included); contracts expose interfaces, enums and records without public setters; integration events live in `IntegrationEvents.V<n>`; commands and queries are sealed records that declare a permission |

They use reflection only (no package). `Assembly.GetReferencedAssemblies()` lists the assemblies the code uses, so the
tests catch a forbidden dependency as soon as code uses it, even through a transitive project reference. For richer
type-level rules, ArchUnitNET (`TngTech.ArchUnitNET.xUnitV3`, Apache-2.0) fits the same project.

## Functional tests of the platform

```csharp
[assembly: AssemblyFixture(typeof(PlatformDatabase))]

public sealed class PlatformDatabase : PlatformDatabaseFixture<Program>;

public sealed class OrderJourneyTests(PlatformDatabase database) : IAsyncLifetime
{
    private PlatformApplicationFactory<Program> _app = null!;

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync(TestContext.Current.CancellationToken);
        _app = new PlatformApplicationFactory<Program>(database.ConnectionString);
    }
    // ...
}
```

- `PlatformDatabaseFixture<TEntryPoint>` starts one PostgreSQL container, builds the host once without background
  services to create every module's tables in its schema, and resets every module schema between tests (Respawn).
- `PlatformApplicationFactory<TEntryPoint>` is the `TestApplicationFactory` of `dotnet-testing` (fake clock, stubbed
  outbound HTTP, `TestAuthHandler`) on that database; permissions travel as the test user's roles
  (`Authorization:PermissionClaimType = roles`).
- `PublishOutboxesAsync()` runs every module's outbox until it is empty, so a test asserts the effect of an integration
  event deterministically; the factory turns the background processors off (`OutboxOptions.Enabled = false`), so no pass
  races the assertions.

## Contract tests

Pin what other modules and services read: the JSON an integration event stores in the outbox (member names, formats,
nesting), and the exported OpenAPI documents. A failing contract test means a breaking change: add a `V2` instead of
editing `V1`, or accept the change knowingly with every consumer.

## The audit script

```bash
bash scripts/audit-architecture.sh <repository-root> --strict
```

| Rule | Finds |
|---|---|
| ARC001 | A project reference the layer does not allow |
| ARC002 | A reference to another module's non-Contracts project, or to Contracts from a domain or contracts project |
| ARC003 | The host referencing a module layer |
| ARC004 | A `using` of another module's internals (also through transitive references), or of a layer of the same module the layer may not use (presentation using the domain) |
| ARC005 | EF Core, ASP.NET Core, drivers, brokers, gRPC or MCP namespaces in domain, application or contracts code |
| ARC006 | A public handler, event handler or endpoint |
| ARC007 | An integration event outside an `IntegrationEvents.V<n>` namespace |
| ARC008 | MediatR, MassTransit, AutoMapper or FluentAssertions and their companion packages (commercial licenses in current versions), in any project file (tests included) or `Directory.Packages.props` |
| ARC009 | A package in a domain project |

Suppress a finding with `audit-architecture: ignore ARCnnn` on the line or the line above, with the reason. The audit
complements the architecture tests rather than repeating them: it works on files before they compile, while the tests
also check compiled shapes (permissions on requests, immutable contracts).

## Verified behavior

Verified with the .NET 10.0.404 SDK on the sample (`create-sample.sh`):

- The scaffold and the sample build with warnings as errors (analyzers `latest-recommended`, code style enforced).
- 42 tests pass without Docker: shared kernel (5), pipeline (14), architecture (12), orders domain (7), orders
  application (2), contracts (2). The 12 Docker tests (outbox and inbox integration, platform journeys) build and need a
  Docker engine to run.
- Mutations caught by the architecture tests: a module application using another module's domain, a public command
  handler (also nested), a mutable class or a record with a public setter in contracts. The audit reports the
  references and public handlers (ARC002, ARC006), a presentation `using` of its domain (ARC004), FluentAssertions in a
  test project and an AutoMapper companion package in `Directory.Packages.props` (ARC008).
- The generated PostgreSQL DDL of both module contexts: required child foreign key, the concurrency token mapped to
  `xmin` (no new column), outbox and inbox in each schema; a child added to a tracked aggregate is `Added`.
- Analyzer findings that shaped the code: CA1716 (`Module` and `Shared` namespaces, a member named `Error`, a parameter
  named `next`), CA1711 (types ending in `EventHandler` or `Delegate`), CA1000 (static members on `Enumeration<T>`),
  IDE0005 (unused global usings in empty projects).
