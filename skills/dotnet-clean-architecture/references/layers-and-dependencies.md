# Layers and dependencies

## Contents

- [The dependency rule](#the-dependency-rule)
- [Allowed project references](#allowed-project-references)
- [What goes in each layer](#what-goes-in-each-layer)
- [Where does it go](#where-does-it-go)
- [Visibility](#visibility)
- [Enforcement](#enforcement)
- [Anti-patterns](#anti-patterns)

## The dependency rule

Dependencies point inward. The domain knows nothing outside itself; the application knows the domain; infrastructure
and presentation are adapters on the outside that implement or call the application. Inner layers declare interfaces
(`IOrderRepository`, `IGetOrderByIdReader`, `ICurrentUser`), outer layers implement them, and the module's composition
root (`Module` project) wires them together. This is the onion (Palermo) and the Clean Architecture (Martin) rule; the
modular monolith adds a second axis: **modules depend on each other's contracts only**.

```text
                 Host ── references ──> <Module>.Module (one per module)
                                             │ composes
        ┌──────────────────────┬─────────────┴──────────┬───────────────────────┐
   Presentation          Infrastructure                 │                 (other modules)
        │  ╲                 │      ╲                   │                       │
        │   ╲──────> Application <───╲── Contracts <────┼── only their Contracts ┘
        │                    │                          │
        │                 Domain ──> SharedKernel <─────┘
        └──> BuildingBlocks.Presentation   Infrastructure ──> BuildingBlocks.Infrastructure
                    └──────────── BuildingBlocks.Application ──> SharedKernel
```

## Allowed project references

Rows reference columns. "Own" means the same module; "other" means another module.

| From \ To | SharedKernel | BB.Application | BB.Infrastructure | BB.Presentation | Own Domain | Own Application | Own Infrastructure | Own Presentation | Own Contracts | Other Contracts | Other module's other projects |
|---|---|---|---|---|---|---|---|---|---|---|---|
| SharedKernel | — | ✗ | ✗ | ✗ | | | | | | | |
| BB.Application | ✓ | — | ✗ | ✗ | | | | | | | |
| BB.Infrastructure | ✓ | ✓ | — | ✗ | | | | | | | |
| BB.Presentation | ✓ | ✓ | ✗ | — | | | | | | | |
| Domain | ✓ | ✗ | ✗ | ✗ | — | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| Contracts | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | — | ✗ | ✗ |
| Application | ✓ | ✓ | ✗ | ✗ | ✓ | — | ✗ | ✗ | ✓ | ✓ | ✗ |
| Infrastructure | ✓ | ✓ | ✓ | ✗ | ✓ | ✓ | — | ✗ | ✓ | ✓ | ✗ |
| Presentation | ✓ | ✓ | ✗ | ✓ | ✗ | ✓ | ✗ | — | ✓ | ✓ | ✗ |
| Module | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ |
| Host | ✓ | ✓ | ✓ | ✓ | only through `<Module>.Module` | | | | | | |

- The **presentation does not use the domain**: endpoints speak commands, queries and results of the application, so a
  change of the model never changes an HTTP contract by accident.
- **Contracts reference only `BuildingBlocks.Application`** (for `IIntegrationEvent`) and, through it, the
  `SharedKernel` (`Result`). Never the module's domain: a contract that exposes an aggregate couples every consumer to it.
- **A test project** may reference whatever it tests; architecture tests reference everything.

## What goes in each layer

| Layer | Contains | Never contains |
|---|---|---|
| Domain | Aggregates, entities, value objects, strongly typed ids, enumerations, domain events, business rules, domain services, specifications, repository interfaces (one per aggregate), error catalogs | EF Core attributes, JSON attributes, logging, `HttpClient`, `DateTime.Now` (the time is passed in), application services |
| Application | Commands and queries with their handlers, validators and results; reader interfaces for queries; domain event handlers; integration event handlers; the module's public API implementation; permissions; workflows (process managers); abstractions of external services the module needs | `DbContext`, SQL, `HttpContext`, claims parsing, broker clients, DTOs of another module's domain |
| Infrastructure | The module's `DbContext`, schema, entity configurations, migrations, repositories, readers (read models), unit of work, outbox and inbox registration, adapters of external systems, caching, background jobs, health checks | Business rules, HTTP endpoints |
| Presentation | HTTP endpoints by version and audience with their request and response records, gRPC services, broker consumers, real-time hubs or event streams, MCP tools, authorization policies of the module | Business rules, data access, domain types in responses |
| Contracts | The public API interface and its models, integration events by version | Logic, domain types, EF or ASP.NET types |
| Module | `IModule` implementation and options: binds configuration and calls each layer's `DependencyInjection` | Anything else |

## Where does it go

| Code | Place |
|---|---|
| A rule that must hold whoever calls (an order needs a line) | Domain: the aggregate method or an `IBusinessRule` |
| A rule that needs data of several aggregates of the same module | Domain service (`Domain/Orders/Services`) called by the handler |
| A rule that needs another module's data | Application handler, reading through that module's public API |
| Input shape (required, lengths, formats before the domain) | `IValidator<TCommand>` next to the command |
| A query result for one screen | `Result` record + reader interface in Application, reader in `Infrastructure/Persistence/ReadModels` |
| Reacting to a change in the same module | Domain event + `IDomainEventHandler` (same transaction) |
| Telling other modules | Domain event handler → `unitOfWork.AddIntegrationEvent(...)` with a contract of `Contracts/IntegrationEvents/V1` |
| Reacting to another module | `IEventHandler<TheirEvent>` in `Application/Features/<Aggregate>/IntegrationEventHandlers` |
| Calling an external system (payments, email) | Interface in `Application/Abstractions/Integrations`, adapter in `Infrastructure/Integrations` with the resilience of `dotnet-resilience` |
| A long-running process across steps or modules | `Application/Workflows` (process manager driven by events), state in the module's schema |
| Mapping request → command and result → response | The endpoint (explicit code, no mapper library) |
| Something two modules both need | A contract of one of them, or a building block if it is technical; never a shared domain project |

## Visibility

- Handlers, validators, domain and integration event handlers, endpoints, repositories, readers and unit-of-work classes
  are `internal sealed`; the module registers them itself (Scrutor scans internal types; `AddInboxHandlers` and
  `MapEndpointsOf` use reflection). Other code reaches the module only through the dispatcher and its contracts.
- Public: commands, queries and their results (the presentation sends them), reader interfaces (infrastructure
  implements them), each layer's `DependencyInjection`, the module's `DbContext` (design-time tools and tests), the
  contracts.
- Unit tests of handlers use `InternalsVisibleTo` (`<InternalsVisibleTo Include="Orders.Application.UnitTests" />`).
- Endpoint request and response records are `internal`: they belong to the HTTP contract, which the OpenAPI document
  describes, not to a .NET API.

## Enforcement

The compiler enforces project references only partly: a reference allowed today can be added tomorrow. Three checks
keep the rule:

1. `tests/Architecture` (built by the scaffold): assembly references per layer, the host, other modules, frameworks in
   inner layers, public handlers and endpoints, contract types, versioned integration events, requests that declare a
   permission. It runs with `dotnet test` and fails the build of the pipeline.
2. `scripts/audit-architecture.sh`: the reference and layer rules on project files and `using` directives, plus
   discouraged packages; useful before the code compiles and in reviews (the compiled-shape rules stay in the tests).
3. Code review of every new `ProjectReference` across modules.

## Anti-patterns

| Anti-pattern | Why it hurts | Instead |
|---|---|---|
| A `Shared.Domain` project used by several modules | Every module couples to every other through it; changes ripple | Each module models its own concepts; share contracts |
| Joins or foreign keys across module schemas | The schema becomes the integration point; modules cannot be split | Copy the data you need (snapshot) or ask the public API |
| One `DbContext` for all modules | Any module can change any table | One context per module, one schema each |
| Endpoints returning entities | The HTTP contract follows the model; over-posting and data leaks | Response records mapped in the endpoint |
| Generic repository `IRepository<T>` over EF Core | Leaks `IQueryable`, hides intent | One repository per aggregate with the methods its use cases need |
| Application services calling other modules' handlers | Hidden coupling to internals | Public API (`IOrdersApi`) or integration events |
| A mediator library with a commercial license | License costs and lock-in | The dispatcher and pipeline behaviors of `BuildingBlocks.Application` |
| Layers per technical kind inside a module (`Dtos/`, `Services/`, `Helpers/`) | A use case is spread over many folders | Folders per aggregate and use case |
