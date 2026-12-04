# Application layer

## Contents

- [Features folders](#features-folders)
- [Commands and queries](#commands-and-queries)
- [Pipeline behaviors](#pipeline-behaviors)
- [Readers for queries](#readers-for-queries)
- [Event handlers](#event-handlers)
- [Public API implementation](#public-api-implementation)
- [Permissions](#permissions)
- [Workflows](#workflows)
- [Registration](#registration)

## Features folders

One folder per use case under its aggregate: `Features/Orders/Commands/CreateOrder/` holds `CreateOrderCommand`,
`CreateOrderHandler`, `CreateOrderValidator` and `CreateOrderResult`. A change to a use case touches one folder.
`Features/<Aggregate>/Shared` holds what several use cases of that aggregate share; `Common/` at the project root what
several aggregates of the module share (mapping helpers, module constants).

## Commands and queries

```csharp
public sealed record CancelOrderCommand(Guid OrderId) : ICommand<CancelOrderResult>, ISecuredRequest
{
    public string RequiredPermission => OrdersPermissions.Write;
}

internal sealed class CancelOrderHandler(IOrderRepository orders, IOrdersUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider timeProvider)
    : ICommandHandler<CancelOrderCommand, CancelOrderResult>
{
    public async Task<Result<CancelOrderResult>> HandleAsync(CancelOrderCommand command, CancellationToken cancellationToken = default)
    {
        // Another customer's order is "not found", not "forbidden": its existence is not revealed.
        Order? order = await orders.FindAsync(new OrderId(command.OrderId), currentUser.Id!, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        Result cancelled = order.Cancel(timeProvider.GetUtcNow());
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        // Two concurrent cancellations: the second one gets Persistence.Concurrency (409), not a second event.
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsFailure ? saved.Error : new CancelOrderResult(command.OrderId);
    }
}
```

- Commands and queries are `sealed record`s with primitive data (no domain types: the presentation builds them) and
  declare a permission (`ISecuredRequest`; `ISecuredRequest.Public` for any authenticated caller). The architecture tests
  check both.
- A command handler loads the aggregate, calls its methods, saves **once** through the module's unit of work and returns
  a `Result`. Expected failures are errors, never exceptions (`csharp-result-pattern`). `SaveChangesAsync` itself returns
  `Result`: `Persistence.Concurrency` when the aggregate changed since it was read (its concurrency token) and
  `Persistence.Duplicate` when a unique index rejected the change; translate them to the module's errors when the
  handler knows more (`Product.DuplicateSku`). A command never returns `bool`: a result record names what happened.
- A query handler reads through a reader interface and never loads aggregates.
- The current time comes from `TimeProvider`, the caller from `ICurrentUser`, the tenant from `ITenantContext`.

## Pipeline behaviors

The dispatcher runs every command and query through the registered `IPipelineBehavior<TRequest, TResponse>`s, the first
registered outermost. One class per behavior serves commands and queries; a behavior that applies to some requests checks
a marker interface. Order (registered by `AddApplicationBuildingBlocks`):

| # | Behavior | Applies to | Does |
|---|---|---|---|
| 1 | `LoggingBehavior` | All | Debug on success; Information with the error code on an expected failure. Never logs the request content |
| 2 | `PerformanceBehavior` | All | Warning above `SlowRequestThreshold` (500 ms) |
| 3 | `AuthorizationBehavior` | All | `ISecuredRequest` required (missing: exception, fail closed); `Forbidden` without the permission |
| 4 | `ValidationBehavior` | All | Every `IValidator<TRequest>`; all errors at once; the handler does not run |
| 5 | `IdempotencyBehavior` | `IIdempotentCommand` | Runs once per key, returns the stored response to repeats; releases the key on failure |
| 6 | `TransactionBehavior` | `ITransactionalCommand<TUnitOfWork>` | One transaction of that module, retried as a whole by the execution strategy |

- Authorization runs **before** validation, so a caller without permission learns nothing about valid values (the order
  of `dotnet-owasp-security`). Endpoint policies remain the first line. Requests that do not come from HTTP
  (integration event handlers, workflows, jobs) have no user: their code wraps the dispatch in
  `using (SystemExecution.Begin())`, which accepts the declared permission; HTTP requests cannot enter that mode.
- These are pipeline behaviors run by the dispatcher rather than the DI decorators of `csharp-design-patterns`:
  one behavior class serves commands and queries, and the order is the registration order. Handlers are internal, so the
  pipeline cannot be skipped from outside the module.
- `IdempotencyBehavior` needs an `IIdempotencyStore` (Valkey adapter of `dotnet-redis-patterns`); it is resolved only for
  idempotent commands. Keys must be 16 to 64 characters of `[A-Za-z0-9_-]` (otherwise 400 `Idempotency.KeyRequired`)
  and are scoped per command type, tenant and caller, so two callers never share a stored response. The response must
  serialize with System.Text.Json. The store is not transactional with the database: when a duplicate must be impossible
  in the data too, add a unique key to the write.
- `TransactionBehavior` is for handlers that save more than once; most handlers save once and need no explicit
  transaction. The operation may run more than once: no calls to other systems inside it. A lost commit acknowledgment
  makes the execution strategy run it again; commands that create rows need an idempotency key (`IIdempotentCommand`)
  or a unique business key on the row (a repeat is `Persistence.Duplicate`). The verified commits of `dotnet-resilience`
  (`SaveChangesOnceAsync`) work on a `DbContext`: use them in infrastructure code that does not raise domain events.

## Readers for queries

```csharp
public interface IGetOrderByIdReader
{
    Task<GetOrderByIdResult?> ReadAsync(Guid orderId, CancellationToken cancellationToken = default);
}
```

The reader interface lives next to the query; its implementation in `Infrastructure/Persistence/ReadModels/<Aggregate>`
projects with `AsNoTracking` (or raw SQL, Dapper) into the result; when the projection needs values EF cannot translate
(an enumeration's name), it loads with `AsNoTracking` and maps in memory, as `GetOrderByIdReader` does. Readers may read denormalized tables kept by
event handlers (read models) when a query is expensive.

## Event handlers

| Kind | Interface | Runs | Typical work |
|---|---|---|---|
| Domain event handler | `IDomainEventHandler<T>` in `Features/<Aggregate>/DomainEventHandlers` | Inside `SaveChangesAsync`, before the commit, same transaction | Change another aggregate of the module; `unitOfWork.AddIntegrationEvent(...)` |
| Integration event handler | `IEventHandler<T>` in `Features/<Aggregate>/IntegrationEventHandlers` | After the publisher committed, through the outbox; behind the consumer's inbox | React to another module: update local data, start a workflow |

- Name handlers after what they do (`PublishOrderCreated`, `RecordSalesWhenOrderCreated`): the analyzers reject names
  ending in `EventHandler` (CA1711), and the name says more.
- A domain event carries what its handlers need (identifiers, lines), so they do not reload the aggregate before it is
  saved.
- Integration event handlers change state through their module's unit of work and save **at most once** (the inbox
  record is saved with that save; several saves need `ExecuteInTransactionAsync`). A failed save throws, so the outbox
  retries the event. They must tolerate events for data they no longer have (a deleted product).

## Public API implementation

```csharp
internal sealed class CatalogApi(IGetProductByIdReader reader) : ICatalogApi
{
    public async Task<Result<ProductSummary>> GetProductSummaryAsync(Guid productId, CancellationToken cancellationToken = default) =>
        await reader.ReadAsync(productId, cancellationToken) is { } product
            ? new ProductSummary(product.ProductId, product.Sku, product.Name, product.Price)
            : ProductErrors.NotFound;
}
```

It reads through readers, not the dispatcher (module-to-module calls skip the end user's permissions of the called
module), and maps to contract models. It is registered by the module's application `DependencyInjection`.

## Permissions

`Permissions/<Module>Permissions.cs` declares the permission strings of the module (`read:orders`, `write:orders`: `{action}:{resource}`, the Auth0 RBAC
convention of `dotnet-auth0`), used by requests and by endpoint policies. The identity provider grants them (Auth0 RBAC `permissions` claim, Keycloak roles
mapped by the claims transformation). `PermissionOptions.PermissionClaimType` selects the claim.

## Workflows

Process managers for flows across modules or long-lived steps (order → payment → shipment): they react to integration
events, keep their state in the module's schema and send commands of their own module or publish events. Keep each step
idempotent (inbox) and model timeouts with scheduled checks, not in-memory timers.

## Registration

```csharp
public static IServiceCollection AddOrdersApplication(this IServiceCollection services)
{
    services.Scan(scan => scan
        .FromAssemblies(typeof(DependencyInjection).Assembly)
        .AddClasses(
            classes => classes.AssignableToAny(typeof(ICommandHandler<,>), typeof(IQueryHandler<,>), typeof(IValidator<>), typeof(IDomainEventHandler<>)),
            publicOnly: false)
        .AsImplementedInterfaces()
        .WithScopedLifetime());
    services.AddScoped<IOrdersApi, OrdersApi>();
    return services;
}
```

Integration event handlers are registered by the module's infrastructure (`AddInboxHandlers<OrdersDbContext>`), which
knows the context of the inbox.
