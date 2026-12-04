# Modules

## Contents

- [Finding module boundaries](#finding-module-boundaries)
- [Contracts](#contracts)
- [Communication between modules](#communication-between-modules)
- [Data ownership](#data-ownership)
- [Outbox and inbox](#outbox-and-inbox)
- [Consistency across modules](#consistency-across-modules)
- [Module composition root](#module-composition-root)
- [Adding a module](#adding-a-module)
- [Extracting a module to a service](#extracting-a-module-to-a-service)

## Finding module boundaries

A module is a **bounded context**: a part of the business with its own language, rules and data, changed by one team
for one reason. Good signs: few calls to other modules per use case, a noun that means something different elsewhere
(a "product" in Catalog is a sellable item, in Inventory a stock position), separate stakeholders.

| Smell | Meaning |
|---|---|
| Most use cases call another module synchronously | The boundary is wrong, or the data should be copied by events |
| Two modules always change together | Merge them |
| A module named after a technical concern (`Common`, `Data`, `Notifications` as a dumping ground) | A building block or a real business capability with its own rules |
| A module with one table and no rules | Probably part of another module |

Start with fewer, larger modules; splitting a module later is cheaper than merging two that grew apart.

## Contracts

`<Module>.Contracts` is the only project another module may reference:

- `PublicApi/I<Module>Api.cs`: in-process queries other modules need right now, answered with `Result<T>` and models of
  `PublicApi/Models` (records). No commands: changes travel as events or through the owning module's endpoints.
- `IntegrationEvents/V1/*.cs`: `sealed record`s implementing `IIntegrationEvent` (`Id`, `OccurredAt` plus data). Version
  rules: add optional members to V1; rename or remove only in a new `V2` type, published side by side until no consumer
  reads V1. The contract test of the module pins the stored JSON of each event
  (`tests/Modules/Orders/Orders.ContractTests`).
- Contracts contain no logic and no domain types; they reference only `BuildingBlocks.Application`.

## Communication between modules

| Need | Mechanism | Example |
|---|---|---|
| Data of another module **now**, to decide | Public API, in process | Orders reads the catalog price when the order is placed (`ICatalogApi.GetProductSummaryAsync`) |
| Tell others that something happened | Integration event through the outbox | `OrderCreatedIntegrationEvent` → Catalog records units sold |
| Keep a local copy of another module's data | Integration events update a read model in the consumer's schema | Orders keeps product names it shows in lists |
| Ask another module to do something | Integration event (eventually consistent), or its endpoint from the client | Billing reacts to `OrderConfirmed` |

- A public API call is a module-to-module trust boundary: the implementation reads through its reader, not the
  dispatcher, so the caller's user does not need the other module's permissions. The calling use case already
  authorized its user.
- Public API calls stay in process today and can become HTTP or gRPC clients when a module is extracted; keep them
  coarse: one call per use case, with batch methods for lists (`ICatalogApi.GetProductSummariesAsync` prices every line of
  an order in one call).
- Never call another module's handler, repository or context, even when the assembly is loaded.

## Data ownership

- **One schema per module** (`orders`, `catalog`), one `DbContext` per module, its own migrations and migrations
  history table in its schema (`MigrationsHistoryTable("__EFMigrationsHistory", schema)`).
- Modules share one database by default; `Modules:<Name>:ConnectionStringName` moves a module to its own database with
  no code change.
- No foreign keys, views or joins across schemas. A reference to another module's entity is a plain identifier column
  (`OrderItem.ProductId`), with a snapshot of the values needed later (product name and price at order time).
- A database user per module (least privilege) is possible because schemas are separate (`dotnet-owasp-security`).

## Outbox and inbox

```text
Orders transaction                                   Catalog
─────────────────────────────────────                ─────────────────────────────────────────
CreateOrderHandler                                   OutboxProcessor<OrdersDbContext> (every 2 s,
  order.Raise(OrderCreatedDomainEvent)                 claims a row, publishes through IEventBus)
  unitOfWork.SaveChangesAsync()                           │
    ├ dispatch domain events (same transaction)           ▼
    │   PublishOrderCreated                          InboxHandlerDecorator<…, CatalogDbContext>
    │     unitOfWork.AddIntegrationEvent(...)          skip if (event, handler) is in catalog.inbox_messages
    └ COMMIT: orders.orders + orders.outbox_messages   RecordSalesWhenOrderCreated + inbox row: one COMMIT
```

- `UnitOfWork<TDbContext>.SaveChangesAsync` dispatches the domain events of tracked aggregates first, so their handlers'
  changes and the outbox rows commit with the change. An integration event never leaves for a change that rolled back.
- `OutboxProcessor<TDbContext>` (one per module) publishes pending rows oldest first. Several instances can run: each row
  is claimed with a conditional update and a lease taken at the claim (`LockedUntil`). A failure increases `Attempts`,
  keeps the error and sets `NextAttemptAt` with exponential backoff and jitter (`RetryBaseDelay`, `RetryMaxDelay`); a row
  that cannot be read (unknown type, invalid JSON) is dead-lettered at once, and any row at `MaxAttempts` waits for an
  operator. Published rows and inbox records are purged after `Retention`.
- The in-process bus runs each consumer in its own scope and runs all of them even when one fails; the failure is
  rethrown, the row is retried later, and the inboxes skip the consumers that already succeeded. One failing module
  never blocks the others' handlers in the same pass.
- Each row stores the `traceparent` of the request that produced the event; the delivery starts an activity of the source
  `<Prefix>.Outbox` linked to it (add the source to the traced sources, `dotnet-opentelemetry`).
- Delivery is **at least once**. `AddInboxHandlers<TDbContext>(applicationAssembly)` puts every `IEventHandler<T>` of a
  module behind its inbox: the `(event id, handler)` primary key makes a second delivery a no-op, also when two
  deliveries race.
- The transport is `IEventBus`: `InMemoryEventBus` inside the monolith; a broker implementation (RabbitMQ in
  `BuildingBlocks.Infrastructure/Messaging/RabbitMQ`) when consumers run in other processes. Handlers do not change.
- Outbox rows store the event type's full name (no assembly, so a module can move to another process) and JSON; restoring
  accepts only loaded types implementing `IIntegrationEvent` (no arbitrary type activation from stored data). Renaming
  the namespace of a published event needs the pending rows to drain first.
- For high volumes, replace the per-row claim with `FOR UPDATE SKIP LOCKED` (PostgreSQL) or `READPAST` (SQL Server)
  as described in `dotnet-redis-patterns` (duplicate processing).

## Consistency across modules

- Inside a module, one transaction per command (a handler saves once) or `ITransactionalCommand<TUnitOfWork>` when a
  handler must save more than once.
- Every aggregate has an optimistic concurrency token (`ApplyDomainConventions`: PostgreSQL `xmin`), so two instances
  changing the same aggregate never lose an update: the second save is `Persistence.Concurrency` (409 for a request, a
  retry for an event handler).
- Across modules, **eventual consistency**: no distributed transaction, no shared transaction across contexts. Design the
  user experience for it (an order is "pending" until stock is confirmed).
- Compensation: when a consumer cannot apply an event (stock not available), it publishes its own event
  (`StockReservationFailed`) and the owner reacts (cancels the order). Model these flows in `Application/Workflows`.
- Idempotency at the edge: commands that clients may retry implement `IIdempotentCommand` (Valkey store, see
  [building-blocks.md](building-blocks.md#sibling-skill-kits)); keys are scoped per caller.

## Module composition root

`<Module>.Module/<Module>Module.cs` implements `IModule`:

```csharp
public sealed class OrdersModule : IModule
{
    public string Name => "Orders";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        OrdersModuleOptions options = configuration.GetSection(OrdersModuleOptions.SectionName).Get<OrdersModuleOptions>() ?? new();
        services.AddOrdersApplication();
        services.AddOrdersInfrastructure(configuration, options.ConnectionStringName);
        services.AddOrdersPresentation();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapOrdersEndpoints();
}
```

The host lists modules explicitly in `Bootstrap/ModuleRegistration.cs` (no assembly scanning): the list is the
deployment's feature set, reviewed like code. The `Module` project's namespace is the module root
(`EnterprisePlatform.Modules.Orders`), because `Module` is a reserved word in Visual Basic (CA1716).

## Adding a module

1. `bash scripts/add-module.sh <repo> Inventory`.
2. Model the domain (aggregates in folders), then use cases one folder each, then endpoints.
3. Contracts: the public API only when another module needs it; integration events for facts others react to.
4. First migration: `dotnet ef migrations add Initial --project src/Modules/Inventory/...Infrastructure
   --startup-project src/Host/...Host --output-dir Persistence/Migrations`.
5. Tests: create `tests/Modules/Inventory/<Project>` when the first behavior worth testing exists (`dotnet-testing`).

## Extracting a module to a service

The structure keeps extraction mechanical:

1. Host the module's `Module` project in its own host (copy of `src/Host` listing one module).
2. Replace the in-process implementation of its public API, for consumers, with an HTTP or gRPC client implementing the
   same `I<Module>Api` (resilience from `dotnet-resilience`).
3. Switch `IEventBus` to the broker for both processes; outbox and inbox stay as they are.
4. Point the module's connection string to its own database (its schema already holds all its data).
