# SharedKernel and BuildingBlocks

## Contents

- [SharedKernel](#sharedkernel)
- [BuildingBlocks.Application](#buildingblocksapplication)
- [BuildingBlocks.Infrastructure](#buildingblocksinfrastructure)
- [BuildingBlocks.Presentation](#buildingblockspresentation)
- [Sibling skill kits](#sibling-skill-kits)
- [What does not belong here](#what-does-not-belong-here)

## SharedKernel

Technology-free primitives every domain may use. No package and no project reference (`DependencyTests` checks it).

| File | Role |
|---|---|
| `Primitives/Entity.cs` | Identity equality by type and `Id`; protected constructor for EF Core |
| `Primitives/AggregateRoot.cs` | Domain events (`Raise`, `DomainEvents`, `ClearDomainEvents`) and `Check(IBusinessRule)` returning `Result` |
| `Primitives/IAggregateRoot.cs` | Non-generic view so infrastructure collects events from any aggregate |
| `Primitives/ValueObject.cs` | Equality by chosen components; prefer a `sealed record` when equality is every field |
| `Primitives/Enumeration.cs` | Smart enum stored by `Id`; `Enumeration.TryFromId<T>` and `Enumeration.List<T>()` (static members live in the non-generic class: CA1000) |
| `Abstractions/IDomainEvent.cs`, `DomainEvent.cs` | `Id` (version 7 GUID) and `OccurredAt` given by the aggregate's caller |
| `Abstractions/IBusinessRule.cs` | `IsBroken()` and `Violation` (an `Error`; the member is not called `Error`, a reserved word in Visual Basic, CA1716) |
| `Results/`, `Errors/` | The kit of `csharp-result-pattern`: `Result`, `Result<T>`, `ResultExtensions`, `Error`, `ErrorType`, in the namespace `<Prefix>.SharedKernel.Results` |

Strongly typed identifiers (`readonly record struct OrderId(Guid Value)`) belong to each module's domain, not here.

## BuildingBlocks.Application

Mechanisms of use cases; packages limited to `Microsoft.Extensions.*.Abstractions` and `Options`.

| Folder | Content |
|---|---|
| `Abstractions/Messaging` | `ICommand<T>`, `IQuery<T>`, handlers, `IDispatcher`, `IPipelineBehavior<TRequest, TResponse>` and `RequestPipelineStep<T>` (the command, query, handler and dispatcher contracts are those of `csharp-design-patterns`; the pipeline behavior is this skill's) |
| `Abstractions/Events` | `IIntegrationEvent`, `IEventBus` (transport), `IEventHandler<T>` (integration events), `IDomainEventHandler<T>` |
| `Abstractions/Persistence` | `IUnitOfWork` (save returning `Result`, outbox, transaction), `ITransactionalCommand<TUnitOfWork>`, `PersistenceErrors` (`Persistence.Concurrency`, `Persistence.Duplicate`) |
| `Abstractions/Identity` | `ICurrentUser`, `ITenantContext`, `IPermissionChecker`, `ISecuredRequest` (the names of `dotnet-owasp-security`), `SystemExecution` for work without a user |
| `Abstractions/Idempotency` | `IIdempotencyStore`, `IIdempotentCommand`, `IdempotencyErrors` (codes of `dotnet-redis-patterns`, `KeyRequired` included) |
| `Abstractions/Caching`, `Storage`, `Notifications` | Interfaces of those services when a module needs them (`IFileStore`, `IEmailSender`) |
| `Behaviors` | The pipeline, see [application-layer.md](application-layer.md#pipeline-behaviors) |
| `Validation` | `IValidator<T>` returning `Result` |
| `Pagination` | `PageRequest` (1 to 100 items, default 20, as `dotnet-input-validation`) and `PagedResult<T>` |
| `Filtering`, `Sorting` | Allow-listed filter and sort fields (`SortField` records mapped to expressions in readers); never free-text field names |

`AddApplicationBuildingBlocks()` registers the behaviors in order; the host calls it once.

## BuildingBlocks.Infrastructure

| Folder | Content |
|---|---|
| `Messaging/InMemory` | `Dispatcher` (runs the behaviors around the handler) and `InMemoryEventBus` (a scope per consumer) |
| `Messaging/Outbox` | `OutboxMessage` (with `traceparent`), `OutboxProcessor<TDbContext>` (backoff, dead-letter, activity source `<Prefix>.Outbox`), `IOutboxProcessor`, `OutboxOptions` |
| `Messaging/Inbox` | `InboxMessage`, `InboxHandlerDecorator<TEvent, THandler, TDbContext>` |
| `Messaging/RabbitMQ` | An `IEventBus` over RabbitMQ.Client 7.x (Apache-2.0 or MPL-2.0) when consumers run in other processes |
| `Persistence` | `UnitOfWork<TDbContext>` (domain events, outbox, transactions in the execution strategy), `DomainEventDispatcher` |
| `Persistence/Extensions` | `ModelBuilder.ApplyDomainConventions()` (concurrency token, domain-generated keys) and `AddOutboxAndInbox()` |
| `Persistence/Converters` | `EnumerationConverter<T>` and other value converters |
| `Persistence/Interceptors` | Auditing or soft-delete interceptors (`entity-framework-core`) |
| `Configuration` | `IModule`, `AddModuleDbContext<T>` (schema, history table, bounded retries, PostgreSQL 18, snake_case), `ConfigureNpgsql` shared with design-time factories, `AddModuleOutbox<T>`, `AddInboxHandlers<T>` |
| `Caching/Redis`, `Caching/Valkey` | Kit of `dotnet-redis-patterns`; adapter of `IIdempotencyStore` over its `RedisIdempotencyStore` |
| `Observability` | Kit of `dotnet-opentelemetry` |
| `Resilience` | Kit of `dotnet-resilience` (`AddResilientHttpClient`, pipelines, resilient workers) |
| `Identity/Keycloak` | Claims transformation of the provider (roles in `realm_access` to `roles`), when Keycloak is the provider |
| `Storage`, `Scheduling`, `HealthChecks` | File stores, scheduled jobs (`PeriodicTimer` with `TimeProvider`, or a scheduler with a permissive license), shared health checks |

`AddInfrastructureBuildingBlocks()` registers the dispatcher, the bus and the clock; `AddModules`/`MapModules` compose
the modules.

## BuildingBlocks.Presentation

| Folder | Content |
|---|---|
| `Http/Abstractions` | `IEndpoint` |
| `Http/Routing` | `MapApiGroup(version, audience, resource, tag)`, `MapEndpointsOf(assembly)` |
| `Http/Versioning` | `ApiAudience` (Shared, Web, Mobile) and `ApiDocuments` (`v1-shared`, `v1-web`, `v1-mobile`) |
| `Http/ProblemDetails` | `ResultHttpExtensions` of `csharp-result-pattern` (`ToHttpResult`, `ToCreatedHttpResult`) and the kit of `dotnet-problem-details`, namespace `Http.Problems` |
| `Http/ExceptionHandling` | The 503 handler of `dotnet-resilience`, registered before the catch-all of `dotnet-problem-details` |
| `Http/Authorization` | `HttpCurrentUser`, `ClaimsPermissionChecker`, `PermissionOptions`; audience policies |
| `Http/Authentication` | Kit of `dotnet-auth0`, or the JWT setup of `dotnet-owasp-security` for other providers |
| `Http/Middleware`, `Filters`, `RateLimiting`, `Cors`, `Serialization` | The security baseline of `dotnet-owasp-security`, endpoint filters of `dotnet-input-validation` |
| `Http/OpenApi` | Document transformers (security schemes, servers) |
| `Grpc/Interceptors` | Logging, error mapping and authorization interceptors (Grpc.AspNetCore, Apache-2.0) |
| `Realtime` | Kit of `dotnet-server-sent-events` |
| `Mcp` | Shared MCP server setup (ModelContextProtocol.AspNetCore, Apache-2.0) |

`AddPresentationBuildingBlocks(configuration)` registers the current user, the permission checker, Problem Details and
one OpenAPI document per version and audience.

## Sibling skill kits

Each kit installs into one building block with that block's namespace. The `<results.namespace>` argument some kits ask
for is `<Prefix>.SharedKernel.Results`.

| Kit | Command (from the repository root, `P=EnterprisePlatform`) |
|---|---|
| Resilience | `install-resilience-kit.sh src/BuildingBlocks/$P.BuildingBlocks.Infrastructure/Resilience $P.BuildingBlocks.Infrastructure.Resilience` |
| Observability | `install-observability-kit.sh src/BuildingBlocks/$P.BuildingBlocks.Infrastructure/Observability $P.BuildingBlocks.Infrastructure.Observability` |
| Valkey | `install-redis-patterns.sh src/BuildingBlocks/$P.BuildingBlocks.Infrastructure/Caching/Valkey $P.BuildingBlocks.Infrastructure.Caching.Valkey $P.SharedKernel.Results` |
| Problem Details | `install-problem-details.sh src/BuildingBlocks/$P.BuildingBlocks.Presentation/Http/ProblemDetails $P.BuildingBlocks.Presentation.Http.Problems --server` |
| Auth0 | `install-auth0-kit.sh src/BuildingBlocks/$P.BuildingBlocks.Presentation/Http/Authentication $P.BuildingBlocks.Presentation.Http.Authentication` |
| Validation | `install-validation.sh src/BuildingBlocks/$P.BuildingBlocks.Presentation/Http/Filters $P.BuildingBlocks.Presentation.Http.Filters $P.SharedKernel.Results --core --http` |
| Server-sent events | `install-sse-kit.sh src/BuildingBlocks/$P.BuildingBlocks.Presentation/Realtime $P.BuildingBlocks.Presentation.Realtime` |

- The infrastructure and presentation building blocks are libraries on `Microsoft.NET.Sdk.Web`
  (`<OutputType>Library</OutputType>`), the SDK the kits were written for, so their implicit usings resolve
  (verified: the Problem Details, resilience, Valkey and validation kits build as installed, with their packages).
- The building blocks import `Result` and `Error` per file, as the kits do, so a kit's own `using` is never redundant;
  the presentation block imports `Http.Problems` globally, so the kits find `ResultHttpExtensions`. The application building block and the
  SharedKernel stay on `Microsoft.NET.Sdk`: they must not see ASP.NET Core.
- `Http/ProblemDetails` uses the namespace `<Prefix>.BuildingBlocks.Presentation.Http.Problems`: a namespace ending in
  `ProblemDetails` hides the `ProblemDetails` type inside it (CS0118 in the kit's code).
- Each kit lists its packages; add their versions to `Directory.Packages.props` (central package management) and the
  references, without versions, to the building block.
- Adapt the kit to the module boundary: a Valkey `IIdempotencyStore` adapter wraps `RedisIdempotencyStore`; the outbox
  worker can derive from `ResilientBackgroundService` of `dotnet-resilience` to back off during outages.

## What does not belong here

- Business concepts, even when two modules have them (each models its own `Customer`, `Money` or `Address`).
- Code used by one module only: it lives in that module.
- A "Common" or "Utils" bucket: every type has a layer and a reason.
- Settings of a module: they live in its `Module` project options (`Modules:<Name>`).
