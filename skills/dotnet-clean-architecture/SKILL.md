---
name: dotnet-clean-architecture
description: Designs, scaffolds and reviews .NET 10 / C# 14 solutions using Clean Architecture (onion layers Domain, Application, Infrastructure, Presentation) inside a modular monolith - one bounded context per module (Domain, Application, Infrastructure, Presentation, Contracts, Module projects), a technology-free SharedKernel and BuildingBlocks per layer. Covers dependency rules between layers and modules, module contracts (public API, versioned integration events), schema, context and migrations per module, outbox and inbox, CQRS with a dispatcher and pipeline behaviors (logging, performance, authorization, validation, idempotency, transaction), endpoints per version and audience (shared, web, mobile), the host as composition root, central package management, .slnx and architecture tests. Ships the full reference tree, scaffolding scripts, a verified two-module sample with tests and an audit. Use when creating or restructuring a solution, adding a module, or deciding where code belongs.
when_to_use: Trigger on "clean architecture", "onion architecture", "hexagonal", "ports and adapters", "modular monolith", "modules", "bounded context", "vertical slice", "solution structure", "folder structure", "project structure", "layers", "domain layer", "application layer", "infrastructure layer", "presentation layer", "SharedKernel", "BuildingBlocks", "Contracts project", "module boundaries", "module communication", "integration events", "domain events", "outbox", "inbox", "CQRS", "dispatcher", "pipeline behaviors", "MediatR alternative", "architecture tests", "where should this code go", "new module", "new solution", "slnx", "Directory.Packages.props".
argument-hint: "[a solution or module to review, a structure to create, or a piece of code to place]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: Clean Architecture (dependency rule), Onion Architecture, Domain-Driven Design (bounded contexts, aggregates, domain events), transactional outbox
---

# Clean Architecture in a modular monolith (.NET 10)

Goal: one deployable host whose business modules are isolated as if they were services: each module is a bounded
context with onion layers, owns its data, and talks to other modules only through its contracts. The structure keeps
the dependency rule checkable by the build and makes extracting a module a mechanical change.

The complete reference tree, unabridged, is in [references/solution-structure.md](references/solution-structure.md).

## Principles

1. **Dependencies point inward.** Domain ← Application ← Infrastructure and Presentation; the module's `Module` project
   composes them; the host references only `Module` projects. Inner layers declare interfaces, outer layers implement
   them.
2. **Modules meet only at their Contracts**: an in-process public API for queries needed now, versioned integration
   events for facts. Never another module's domain, handlers, context or tables.
3. **Each module owns its data**: its schema, its context, its migrations and history table; no cross-schema joins or
   foreign keys. Copy what you need (snapshots) or ask the public API.
4. **Consistency is local, then eventual.** One transaction per command inside a module; integration events leave
   through the outbox after the commit and arrive once through the consumer's inbox.
5. **Shared code is technical or primitive.** `SharedKernel` holds primitives without technology (`Entity`, `Result`);
   `BuildingBlocks` hold mechanisms per layer. Business concepts are never shared: each module models its own.
6. **Folders follow the business.** By aggregate and use case inside layers; by version and audience inside presentation.
7. **Every request goes through the pipeline**: handlers are internal and reached through `IDispatcher`, whose behaviors
   log, time, authorize (fail closed), validate, deduplicate and wrap transactions.
8. **The rules are tested.** `tests/Architecture` fails the build on a forbidden dependency, a public handler, a mutable
   contract, an unversioned event or a request without a permission; `audit-architecture.sh` checks project files, `using`
   directives and packages before the code compiles.
9. **Free, permissive libraries only.** No MediatR, MassTransit or AutoMapper (commercial in current versions): the
   dispatcher, outbox and explicit mapping cover them.

## Layers at a glance

| Project | Holds | References |
|---|---|---|
| `SharedKernel` | Entity, AggregateRoot, ValueObject, Enumeration, domain event and business rule abstractions, Result and Error | Nothing |
| `BuildingBlocks.Application` | CQRS contracts, pipeline behaviors, validation, pagination, identity, persistence, events and idempotency abstractions | SharedKernel |
| `BuildingBlocks.Infrastructure` | Dispatcher, in-process bus, outbox and inbox, module context registration, converters; resilience, Valkey, OpenTelemetry kits | BuildingBlocks.Application |
| `BuildingBlocks.Presentation` | `IEndpoint`, routes per version and audience, OpenAPI documents, Problem Details, current user and permissions | BuildingBlocks.Application |
| `<Module>.Domain` | Aggregates, value objects, events, rules, repository interfaces | SharedKernel |
| `<Module>.Application` | Commands, queries, handlers, validators, readers, event handlers, public API, permissions | Domain, own and other Contracts, BB.Application |
| `<Module>.Infrastructure` | Context and schema, configurations, repositories, readers, unit of work, outbox, inbox, integrations | Application, BB.Infrastructure |
| `<Module>.Presentation` | Endpoints, gRPC, consumers, real time, MCP | Application, Contracts, BB.Presentation |
| `<Module>.Contracts` | `I<Module>Api`, its models, `IntegrationEvents/V1` | BB.Application |
| `<Module>.Module` | `IModule` and options | The module's layers |
| `Host` | Program and Bootstrap: composition only | BuildingBlocks, `<Module>.Module` |

Full matrix and placement guide: [references/layers-and-dependencies.md](references/layers-and-dependencies.md).

## Workflow

- [ ] 1. **New solution**: `bash ${CLAUDE_SKILL_DIR}/scripts/scaffold-solution.sh <dir> <Prefix>` (needs the sibling
      skills `csharp-coding-standards`, `csharp-result-pattern` and `dotnet-testing`). Existing solution: map it to the
      tree and run the audit first.
- [ ] 2. **Find the modules** (bounded contexts), fewer and larger first
      ([references/modules.md](references/modules.md#finding-module-boundaries)); `add-module.sh <dir> <Module>` each.
- [ ] 3. **Domain** per aggregate: factories returning `Result`, private setters, events, rules, repository interface
      ([references/domain-layer.md](references/domain-layer.md)).
- [ ] 4. **Use cases** one folder each: command or query (sealed record with a permission), handler, validator, result,
      reader ([references/application-layer.md](references/application-layer.md)).
- [ ] 5. **Infrastructure**: configurations, repository, readers, `AddInboxHandlers`, first migration
      ([references/infrastructure-layer.md](references/infrastructure-layer.md)).
- [ ] 6. **Endpoints** under `Http/Endpoints/V1/{Shared|Web|Mobile}/<Aggregate>/<UseCase>`
      ([references/presentation-layer.md](references/presentation-layer.md)).
- [ ] 7. **Contracts**: public API only when another module needs it; integration events from domain event handlers.
- [ ] 8. **Sibling kits** into their building blocks: resilience, observability, Valkey, Problem Details, security,
      authentication ([references/building-blocks.md](references/building-blocks.md#sibling-skill-kits)).
- [ ] 9. **Tests** where they pay off, the architecture tests always
      ([references/testing-and-enforcement.md](references/testing-and-enforcement.md)).
- [ ] 10. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-architecture.sh <dir> --strict`.

## Example

A use case across two modules (from the sample, `create-sample.sh`):

```csharp
// Orders.Application: prices come from the catalog's public API (Contracts), the order is saved once; a domain event
// handler stores OrderCreatedIntegrationEvent in the orders outbox in the same transaction.
internal sealed class CreateOrderHandler(ICatalogApi catalog, IOrderRepository orders, IOrdersUnitOfWork unitOfWork,
    ICurrentUser currentUser, TimeProvider timeProvider) : ICommandHandler<CreateOrderCommand, CreateOrderResult>
{
    public async Task<Result<CreateOrderResult>> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken = default)
    {
        Result<ShippingAddress> address = ShippingAddress.Create(command.Street, command.City, command.PostalCode, command.CountryCode);
        if (address.IsFailure)
        {
            return address.Error;
        }

        // One call to the other module for every line (a batch), not one call per line.
        IReadOnlyList<ProductSummary> products = await catalog.GetProductSummariesAsync([.. command.Lines.Select(line => line.ProductId).Distinct()], cancellationToken);
        Dictionary<Guid, ProductSummary> byId = products.ToDictionary(product => product.ProductId);
        List<(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity)> lines = [];
        foreach (CreateOrderLine line in command.Lines)
        {
            if (!byId.TryGetValue(line.ProductId, out ProductSummary? product))
            {
                return OrderErrors.UnknownProduct;
            }

            lines.Add((product.ProductId, product.Name, product.Price, line.Quantity));
        }

        Result<Order> created = Order.Create(currentUser.Id!, address.Value, lines, timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result<CreateOrderResult>.Failure(created.Errors);
        }

        orders.Add(created.Value);
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);  // Persistence.Concurrency / Duplicate as 409
        return saved.IsFailure ? saved.Error : new CreateOrderResult(created.Value.Id.Value, created.Value.Total);
    }
}

// Catalog.Application: reacts to the orders module's event, once per event (inbox), in the catalog schema. A failed save
// (another instance changed the product) throws, and the outbox retries the event with backoff.
internal sealed class RecordSalesWhenOrderCreated(IProductRepository products, ICatalogUnitOfWork unitOfWork)
    : IEventHandler<OrderCreatedIntegrationEvent>
{
    public async Task HandleAsync(OrderCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        foreach (OrderCreatedLine line in integrationEvent.Lines)
        {
            if (await products.FindAsync(new ProductId(line.ProductId), cancellationToken) is { } product)
            {
                product.RecordSale(line.Quantity);
            }
        }

        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            throw new InvalidOperationException($"Recording the sales of order {integrationEvent.OrderId} failed with {saved.Error.Code}.");
        }
    }
}
```

## Behavior verified on .NET 10

| Check | Result |
|---|---|
| Scaffold + two modules + sample, warnings as errors | Builds with 0 warnings |
| Tests without Docker | 42 of 42 pass (shared kernel, pipeline, architecture, domain, handler, contracts) |
| Tests with Docker (outbox and inbox on PostgreSQL 18, platform journeys over HTTP) | Build; need a Docker engine to run |
| Architecture tests against mutations | A module using another module's domain, a public handler and a mutable contract class each fail a test |
| Empty test project | `dotnet test` fails with exit code 8 (no tests), so `add-module.sh` creates no test projects |

## What not to do

- A shared domain project, one context for every module, or joins across module schemas.
- A module referencing another module's Domain, Application, Infrastructure or Presentation.
- Publishing an integration event before the transaction commits, or handling one without an inbox.
- Business rules in endpoints, consumers, behaviors or building blocks.
- Domain types in HTTP responses or in contracts.
- Assembly scanning to discover modules: the host lists them explicitly.
- Editing `V1` of an integration event or endpoint in a breaking way instead of adding `V2`.
- Test projects created empty "for later".

## Related skills

- `csharp-result-pattern`: `Result` and `Error` of the SharedKernel, `ToHttpResult` in the presentation.
- `csharp-design-patterns`: CQRS, Repository, Unit of Work, Specification, Decorator, Outbox; the same dispatcher contracts.
- `entity-framework-core`: providers, configurations, migrations and bundles per module context.
- `dotnet-problem-details`: error bodies, problem types and `errorCodes`.
- `dotnet-input-validation`: request validation, paging limits, message envelopes.
- `dotnet-owasp-security`: deny-by-default authorization, strict JSON, the security baseline, decorator order.
- `dotnet-auth0`: authentication and per-client policies for the web and mobile audiences.
- `dotnet-resilience`: outbound clients, the 503 handler, probes, workers that survive outages.
- `dotnet-redis-patterns`: Valkey caching, idempotency store, locks, `SKIP LOCKED` queues.
- `dotnet-opentelemetry`: traces across modules and through the outbox.
- `dotnet-server-sent-events`: real-time updates from modules.
- `dotnet-testing`: test value, Testcontainers, the test kit of `tests/Testing`.
- `csharp-coding-standards`: naming, `.editorconfig`, analyzers and `Directory.Build.*`.
- `csharp-algorithm-complexity`: cost of readers and batch operations.
- `git-no-ai-attribution`: when committing the scaffold or changes made with this skill.

## References

- [references/solution-structure.md](references/solution-structure.md) — the complete reference tree, the shared parts, how to read it, what the scripts generate.
- [references/layers-and-dependencies.md](references/layers-and-dependencies.md) — dependency rule, reference matrix, what goes where, visibility, enforcement, anti-patterns.
- [references/modules.md](references/modules.md) — boundaries, contracts, communication, data ownership, outbox and inbox, consistency, composition root, extraction.
- [references/building-blocks.md](references/building-blocks.md) — SharedKernel and the three BuildingBlocks, where each sibling kit installs.
- [references/domain-layer.md](references/domain-layer.md) — aggregates, entities, value objects, identifiers, enumerations, rules, events, repositories.
- [references/application-layer.md](references/application-layer.md) — features folders, commands and queries, pipeline behaviors, readers, event handlers, public API, permissions, workflows.
- [references/infrastructure-layer.md](references/infrastructure-layer.md) — module context and schema, migrations, repositories and readers, unit of work, outbox, integrations, health checks.
- [references/presentation-layer.md](references/presentation-layer.md) — endpoints, versions and audiences, OpenAPI documents, authorization, gRPC, consumers, real time, MCP.
- [references/host-and-configuration.md](references/host-and-configuration.md) — host bootstrap, configuration, root files, containers, pipelines, documentation.
- [references/testing-and-enforcement.md](references/testing-and-enforcement.md) — test projects, architecture tests, platform fixtures, contract tests, the audit.
- [references/libraries.md](references/libraries.md) — packages, versions and licenses.
- [references/sources.md](references/sources.md) — sources.

## Scripts and assets

| Path | Content |
|---|---|
| `scripts/scaffold-solution.sh` | New solution with the layout, the sibling kits and the `.slnx` |
| `scripts/add-module.sh` | A module's six projects, registered in the solution, the host and the architecture tests |
| `scripts/create-sample.sh` | The solution plus the Orders and Catalog sample and their tests |
| `scripts/audit-architecture.sh` | Rules ARC001–ARC009 on project files and code |
| `assets/template` | Root files, SharedKernel, BuildingBlocks, Host, `tests/Testing`, `tests/Architecture`, shared unit and integration tests |
| `assets/module-template` | The six projects of a module (token `ModuleTemplate`) |
| `assets/sample` | Orders and Catalog modules (public API, integration event, outbox and inbox, endpoints per audience) and their tests |
