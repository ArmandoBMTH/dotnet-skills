# Solution structure

The reference layout of a modular monolith with Clean Architecture (onion) layers. It is the shape the scripts create
(`scaffold-solution.sh`, `add-module.sh`) and the audit checks. `EnterprisePlatform` is the solution prefix; `Orders`,
`Catalog`, `Inventory`, `Billing`, `Identity` and `Notifications` are example modules (bounded contexts). Folders appear
when they have content: a module without gRPC has no `Grpc/` folder.

## Contents

- [The tree](#the-tree)
- [The four shared parts](#the-four-shared-parts)
- [Reading the tree](#reading-the-tree)
- [What the scripts generate](#what-the-scripts-generate)

## The tree

```text
EnterprisePlatform/
│
├── EnterprisePlatform.slnx
├── Directory.Build.props
├── Directory.Build.targets
├── Directory.Packages.props
├── global.json
├── NuGet.config
├── .editorconfig
├── .gitignore
├── .dockerignore
├── .env.example
├── README.md
│
├── src/
│   │
│   ├── SharedKernel/
│   │   └── EnterprisePlatform.SharedKernel/
│   │       ├── EnterprisePlatform.SharedKernel.csproj
│   │       ├── GlobalUsings.cs
│   │       │
│   │       ├── Primitives/
│   │       │   ├── Entity.cs
│   │       │   ├── AggregateRoot.cs
│   │       │   ├── ValueObject.cs
│   │       │   └── Enumeration.cs
│   │       │
│   │       ├── Abstractions/
│   │       │   ├── IDomainEvent.cs
│   │       │   └── IBusinessRule.cs
│   │       │
│   │       ├── Results/
│   │       │   ├── Result.cs
│   │       │   ├── ResultOfT.cs
│   │       │   └── ResultExtensions.cs
│   │       │
│   │       ├── Errors/
│   │       │   ├── Error.cs
│   │       │   ├── ErrorType.cs
│   │       │   └── ValidationError.cs
│   │       │
│   │       ├── Exceptions/
│   │       ├── Specifications/
│   │       └── Guards/
│   │
│   │
│   ├── BuildingBlocks/
│   │   │
│   │   ├── EnterprisePlatform.BuildingBlocks.Application/
│   │   │   ├── EnterprisePlatform.BuildingBlocks.Application.csproj
│   │   │   │
│   │   │   ├── Abstractions/
│   │   │   │   ├── Messaging/
│   │   │   │   │   ├── ICommand.cs
│   │   │   │   │   ├── ICommandHandler.cs
│   │   │   │   │   ├── IQuery.cs
│   │   │   │   │   ├── IQueryHandler.cs
│   │   │   │   │   └── IDispatcher.cs
│   │   │   │   │
│   │   │   │   ├── Events/
│   │   │   │   │   ├── IIntegrationEvent.cs
│   │   │   │   │   ├── IEventBus.cs
│   │   │   │   │   └── IEventHandler.cs
│   │   │   │   │
│   │   │   │   ├── Persistence/
│   │   │   │   │   └── IUnitOfWork.cs
│   │   │   │   │
│   │   │   │   ├── Identity/
│   │   │   │   │   ├── ICurrentUser.cs
│   │   │   │   │   ├── ITenantContext.cs
│   │   │   │   │   └── IPermissionChecker.cs
│   │   │   │   │
│   │   │   │   ├── Caching/
│   │   │   │   ├── Storage/
│   │   │   │   ├── Notifications/
│   │   │   │   └── Idempotency/
│   │   │   │
│   │   │   ├── Behaviors/
│   │   │   │   ├── LoggingBehavior.cs
│   │   │   │   ├── ValidationBehavior.cs
│   │   │   │   ├── AuthorizationBehavior.cs
│   │   │   │   ├── TransactionBehavior.cs
│   │   │   │   ├── PerformanceBehavior.cs
│   │   │   │   └── IdempotencyBehavior.cs
│   │   │   │
│   │   │   ├── Pagination/
│   │   │   ├── Filtering/
│   │   │   ├── Sorting/
│   │   │   └── Validation/
│   │   │
│   │   │
│   │   ├── EnterprisePlatform.BuildingBlocks.Infrastructure/
│   │   │   ├── EnterprisePlatform.BuildingBlocks.Infrastructure.csproj
│   │   │   │
│   │   │   ├── Persistence/
│   │   │   │   ├── Interceptors/
│   │   │   │   ├── Converters/
│   │   │   │   └── Extensions/
│   │   │   │
│   │   │   ├── Messaging/
│   │   │   │   ├── InMemory/
│   │   │   │   ├── RabbitMQ/
│   │   │   │   ├── Outbox/
│   │   │   │   └── Inbox/
│   │   │   │
│   │   │   ├── Caching/
│   │   │   │   ├── Redis/
│   │   │   │   └── Valkey/
│   │   │   │
│   │   │   ├── Identity/
│   │   │   │   └── Keycloak/
│   │   │   │
│   │   │   ├── Storage/
│   │   │   │   ├── Local/
│   │   │   │   └── ObjectStorage/
│   │   │   │
│   │   │   ├── Observability/
│   │   │   │   ├── Logging/
│   │   │   │   ├── Metrics/
│   │   │   │   ├── Tracing/
│   │   │   │   └── OpenTelemetry/
│   │   │   │
│   │   │   ├── Scheduling/
│   │   │   ├── Resilience/
│   │   │   ├── HealthChecks/
│   │   │   └── Configuration/
│   │   │
│   │   │
│   │   └── EnterprisePlatform.BuildingBlocks.Presentation/
│   │       ├── EnterprisePlatform.BuildingBlocks.Presentation.csproj
│   │       │
│   │       ├── Http/
│   │       │   ├── Abstractions/
│   │       │   │   └── IEndpoint.cs
│   │       │   ├── Routing/
│   │       │   ├── Versioning/
│   │       │   ├── Middleware/
│   │       │   ├── Filters/
│   │       │   ├── ExceptionHandling/
│   │       │   ├── ProblemDetails/
│   │       │   ├── Authentication/
│   │       │   ├── Authorization/
│   │       │   ├── RateLimiting/
│   │       │   ├── Cors/
│   │       │   ├── Serialization/
│   │       │   └── OpenApi/
│   │       │
│   │       ├── Grpc/
│   │       │   └── Interceptors/
│   │       ├── Realtime/
│   │       └── Mcp/
│   │
│   │
│   ├── Modules/
│   │   │
│   │   ├── Orders/
│   │   │   │
│   │   │   ├── EnterprisePlatform.Modules.Orders.Domain/
│   │   │   │   ├── EnterprisePlatform.Modules.Orders.Domain.csproj
│   │   │   │   ├── GlobalUsings.cs
│   │   │   │   │
│   │   │   │   ├── Orders/
│   │   │   │   │   ├── Order.cs
│   │   │   │   │   ├── OrderId.cs
│   │   │   │   │   ├── OrderErrors.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Entities/
│   │   │   │   │   │   └── OrderItem.cs
│   │   │   │   │   │
│   │   │   │   │   ├── ValueObjects/
│   │   │   │   │   │   ├── OrderNumber.cs
│   │   │   │   │   │   └── ShippingAddress.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Enumerations/
│   │   │   │   │   │   └── OrderStatus.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Events/
│   │   │   │   │   │   ├── OrderCreatedDomainEvent.cs
│   │   │   │   │   │   └── OrderCancelledDomainEvent.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Rules/
│   │   │   │   │   ├── Services/
│   │   │   │   │   ├── Specifications/
│   │   │   │   │   └── Repositories/
│   │   │   │   │       └── IOrderRepository.cs
│   │   │   │   │
│   │   │   │   ├── Returns/
│   │   │   │   │   ├── Return.cs
│   │   │   │   │   ├── ReturnId.cs
│   │   │   │   │   ├── Entities/
│   │   │   │   │   ├── Events/
│   │   │   │   │   └── Repositories/
│   │   │   │   │
│   │   │   │   └── Shared/
│   │   │   │       └── ValueObjects/
│   │   │   │
│   │   │   │
│   │   │   ├── EnterprisePlatform.Modules.Orders.Application/
│   │   │   │   ├── EnterprisePlatform.Modules.Orders.Application.csproj
│   │   │   │   ├── DependencyInjection.cs
│   │   │   │   ├── GlobalUsings.cs
│   │   │   │   │
│   │   │   │   ├── Abstractions/
│   │   │   │   │   ├── Persistence/
│   │   │   │   │   │   └── IOrdersUnitOfWork.cs
│   │   │   │   │   ├── Integrations/
│   │   │   │   │   └── Services/
│   │   │   │   │
│   │   │   │   ├── Features/
│   │   │   │   │   │
│   │   │   │   │   ├── Orders/
│   │   │   │   │   │   ├── Commands/
│   │   │   │   │   │   │   │
│   │   │   │   │   │   │   ├── CreateOrder/
│   │   │   │   │   │   │   │   ├── CreateOrderCommand.cs
│   │   │   │   │   │   │   │   ├── CreateOrderHandler.cs
│   │   │   │   │   │   │   │   ├── CreateOrderValidator.cs
│   │   │   │   │   │   │   │   └── CreateOrderResult.cs
│   │   │   │   │   │   │   │
│   │   │   │   │   │   │   ├── UpdateOrder/
│   │   │   │   │   │   │   ├── ConfirmOrder/
│   │   │   │   │   │   │   └── CancelOrder/
│   │   │   │   │   │   │
│   │   │   │   │   │   ├── Queries/
│   │   │   │   │   │   │   │
│   │   │   │   │   │   │   ├── GetOrderById/
│   │   │   │   │   │   │   │   ├── GetOrderByIdQuery.cs
│   │   │   │   │   │   │   │   ├── GetOrderByIdHandler.cs
│   │   │   │   │   │   │   │   ├── GetOrderByIdResult.cs
│   │   │   │   │   │   │   │   └── IGetOrderByIdReader.cs
│   │   │   │   │   │   │   │
│   │   │   │   │   │   │   ├── GetOrders/
│   │   │   │   │   │   │   └── GetOrderSummary/
│   │   │   │   │   │   │
│   │   │   │   │   │   ├── DomainEventHandlers/
│   │   │   │   │   │   ├── IntegrationEventHandlers/
│   │   │   │   │   │   └── Shared/
│   │   │   │   │   │
│   │   │   │   │   ├── Returns/
│   │   │   │   │   │   ├── Commands/
│   │   │   │   │   │   │   ├── RequestReturn/
│   │   │   │   │   │   │   └── ApproveReturn/
│   │   │   │   │   │   ├── Queries/
│   │   │   │   │   │   └── DomainEventHandlers/
│   │   │   │   │   │
│   │   │   │   │   └── Reporting/
│   │   │   │   │       └── Queries/
│   │   │   │   │
│   │   │   │   ├── PublicApi/
│   │   │   │   │   └── OrdersApi.cs
│   │   │   │   │
│   │   │   │   ├── Workflows/
│   │   │   │   ├── Permissions/
│   │   │   │   └── Common/
│   │   │   │
│   │   │   │
│   │   │   ├── EnterprisePlatform.Modules.Orders.Infrastructure/
│   │   │   │   ├── EnterprisePlatform.Modules.Orders.Infrastructure.csproj
│   │   │   │   ├── DependencyInjection.cs
│   │   │   │   ├── GlobalUsings.cs
│   │   │   │   │
│   │   │   │   ├── Persistence/
│   │   │   │   │   ├── OrdersDbContext.cs
│   │   │   │   │   ├── OrdersDbContextFactory.cs
│   │   │   │   │   ├── OrdersUnitOfWork.cs
│   │   │   │   │   ├── Schemas.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Configurations/
│   │   │   │   │   │   ├── OrderConfiguration.cs
│   │   │   │   │   │   └── OrderItemConfiguration.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Repositories/
│   │   │   │   │   │   ├── OrderRepository.cs
│   │   │   │   │   │   └── ReturnRepository.cs
│   │   │   │   │   │
│   │   │   │   │   ├── ReadModels/
│   │   │   │   │   │   ├── Orders/
│   │   │   │   │   │   ├── Returns/
│   │   │   │   │   │   └── Reporting/
│   │   │   │   │   │
│   │   │   │   │   ├── Migrations/
│   │   │   │   │   └── Seeders/
│   │   │   │   │
│   │   │   │   ├── Messaging/
│   │   │   │   │   ├── Outbox/
│   │   │   │   │   ├── Inbox/
│   │   │   │   │   └── Publishers/
│   │   │   │   │
│   │   │   │   ├── Integrations/
│   │   │   │   ├── Caching/
│   │   │   │   ├── BackgroundJobs/
│   │   │   │   ├── HealthChecks/
│   │   │   │   └── Configuration/
│   │   │   │
│   │   │   │
│   │   │   ├── EnterprisePlatform.Modules.Orders.Presentation/
│   │   │   │   ├── EnterprisePlatform.Modules.Orders.Presentation.csproj
│   │   │   │   ├── DependencyInjection.cs
│   │   │   │   ├── GlobalUsings.cs
│   │   │   │   │
│   │   │   │   ├── Http/
│   │   │   │   │   ├── EndpointRegistration.cs
│   │   │   │   │   │
│   │   │   │   │   ├── Endpoints/
│   │   │   │   │   │   ├── V1/
│   │   │   │   │   │   │   ├── Shared/
│   │   │   │   │   │   │   │   ├── Orders/
│   │   │   │   │   │   │   │   │   ├── GetOrderById/
│   │   │   │   │   │   │   │   │   │   ├── GetOrderByIdEndpoint.cs
│   │   │   │   │   │   │   │   │   │   └── GetOrderByIdResponse.cs
│   │   │   │   │   │   │   │   │   └── CancelOrder/
│   │   │   │   │   │   │   │   └── Returns/
│   │   │   │   │   │   │   │
│   │   │   │   │   │   │   ├── Web/
│   │   │   │   │   │   │   │   ├── Orders/
│   │   │   │   │   │   │   │   │   ├── CreateOrder/
│   │   │   │   │   │   │   │   │   │   ├── CreateOrderEndpoint.cs
│   │   │   │   │   │   │   │   │   │   ├── CreateOrderRequest.cs
│   │   │   │   │   │   │   │   │   │   └── CreateOrderResponse.cs
│   │   │   │   │   │   │   │   │   └── GetOrders/
│   │   │   │   │   │   │   │   ├── Returns/
│   │   │   │   │   │   │   │   └── Reporting/
│   │   │   │   │   │   │   │
│   │   │   │   │   │   │   └── Mobile/
│   │   │   │   │   │   │       ├── Orders/
│   │   │   │   │   │   │       │   ├── CreateOrder/
│   │   │   │   │   │   │       │   └── GetOrderSummary/
│   │   │   │   │   │   │       ├── Returns/
│   │   │   │   │   │   │       └── Synchronization/
│   │   │   │   │   │   │
│   │   │   │   │   │   └── V2/
│   │   │   │   │   │       ├── Shared/
│   │   │   │   │   │       ├── Web/
│   │   │   │   │   │       └── Mobile/
│   │   │   │   │   │
│   │   │   │   │   ├── Authorization/
│   │   │   │   │   └── Filters/
│   │   │   │   │
│   │   │   │   ├── Grpc/
│   │   │   │   │   ├── V1/
│   │   │   │   │   │   ├── Protos/
│   │   │   │   │   │   └── Services/
│   │   │   │   │   └── V2/
│   │   │   │   │
│   │   │   │   ├── Messaging/
│   │   │   │   │   └── Consumers/
│   │   │   │   │
│   │   │   │   ├── Realtime/
│   │   │   │   │   ├── Hubs/
│   │   │   │   │   └── Contracts/
│   │   │   │   │
│   │   │   │   └── Mcp/
│   │   │   │       ├── Tools/
│   │   │   │       ├── Resources/
│   │   │   │       └── Prompts/
│   │   │   │
│   │   │   │
│   │   │   ├── EnterprisePlatform.Modules.Orders.Contracts/
│   │   │   │   ├── EnterprisePlatform.Modules.Orders.Contracts.csproj
│   │   │   │   │
│   │   │   │   ├── PublicApi/
│   │   │   │   │   ├── IOrdersApi.cs
│   │   │   │   │   └── Models/
│   │   │   │   │       ├── OrderSummary.cs
│   │   │   │   │       └── OrderPaymentInfo.cs
│   │   │   │   │
│   │   │   │   └── IntegrationEvents/
│   │   │   │       ├── V1/
│   │   │   │       │   ├── OrderCreatedIntegrationEvent.cs
│   │   │   │       │   └── OrderCancelledIntegrationEvent.cs
│   │   │   │       └── V2/
│   │   │   │
│   │   │   │
│   │   │   └── EnterprisePlatform.Modules.Orders.Module/
│   │   │       ├── EnterprisePlatform.Modules.Orders.Module.csproj
│   │   │       ├── OrdersModule.cs
│   │   │       └── OrdersModuleOptions.cs
│   │   │
│   │   │
│   │   ├── Catalog/
│   │   │   ├── EnterprisePlatform.Modules.Catalog.Domain/
│   │   │   ├── EnterprisePlatform.Modules.Catalog.Application/
│   │   │   ├── EnterprisePlatform.Modules.Catalog.Infrastructure/
│   │   │   ├── EnterprisePlatform.Modules.Catalog.Presentation/
│   │   │   ├── EnterprisePlatform.Modules.Catalog.Contracts/
│   │   │   └── EnterprisePlatform.Modules.Catalog.Module/
│   │   │
│   │   ├── Inventory/
│   │   │   ├── EnterprisePlatform.Modules.Inventory.Domain/
│   │   │   ├── EnterprisePlatform.Modules.Inventory.Application/
│   │   │   ├── EnterprisePlatform.Modules.Inventory.Infrastructure/
│   │   │   ├── EnterprisePlatform.Modules.Inventory.Presentation/
│   │   │   ├── EnterprisePlatform.Modules.Inventory.Contracts/
│   │   │   └── EnterprisePlatform.Modules.Inventory.Module/
│   │   │
│   │   ├── Billing/
│   │   │   ├── EnterprisePlatform.Modules.Billing.Domain/
│   │   │   ├── EnterprisePlatform.Modules.Billing.Application/
│   │   │   ├── EnterprisePlatform.Modules.Billing.Infrastructure/
│   │   │   ├── EnterprisePlatform.Modules.Billing.Presentation/
│   │   │   ├── EnterprisePlatform.Modules.Billing.Contracts/
│   │   │   └── EnterprisePlatform.Modules.Billing.Module/
│   │   │
│   │   ├── Identity/
│   │   │   └── ...
│   │   │
│   │   └── Notifications/
│   │       └── ...
│   │
│   │
│   └── Host/
│       └── EnterprisePlatform.Host/
│           ├── EnterprisePlatform.Host.csproj
│           ├── Program.cs
│           ├── appsettings.json
│           ├── appsettings.Development.json
│           ├── appsettings.Production.json
│           ├── Dockerfile
│           │
│           ├── Bootstrap/
│           │   ├── ModuleRegistration.cs
│           │   ├── ServiceRegistration.cs
│           │   ├── MiddlewareRegistration.cs
│           │   └── EndpointRegistration.cs
│           │
│           ├── Configuration/
│           ├── Lifecycle/
│           ├── Health/
│           └── Properties/
│               └── launchSettings.json
│
│
├── tests/
│   ├── SharedKernel/
│   │   └── SharedKernel.UnitTests/
│   │
│   ├── BuildingBlocks/
│   │   ├── Application.UnitTests/
│   │   └── Infrastructure.IntegrationTests/
│   │
│   ├── Modules/
│   │   ├── Orders/
│   │   │   ├── Orders.Domain.UnitTests/
│   │   │   ├── Orders.Application.UnitTests/
│   │   │   ├── Orders.Infrastructure.IntegrationTests/
│   │   │   ├── Orders.Presentation.FunctionalTests/
│   │   │   ├── Orders.ContractTests/
│   │   │   └── Orders.ArchitectureTests/
│   │   │
│   │   ├── Catalog/
│   │   ├── Inventory/
│   │   └── Billing/
│   │
│   ├── Architecture/
│   │   ├── ModuleBoundaryTests.cs
│   │   ├── DependencyTests.cs
│   │   └── LayerIsolationTests.cs
│   │
│   ├── EndToEnd/
│   └── Testing/
│       ├── Fixtures/
│       ├── Builders/
│       ├── Factories/
│       └── TestContainers/
│
├── contracts/
│   ├── openapi/
│   │   ├── v1/
│   │   │   ├── shared.json
│   │   │   ├── web.json
│   │   │   └── mobile.json
│   │   └── v2/
│   └── events/
│       ├── orders/
│       ├── inventory/
│       └── billing/
│
├── deploy/
│   ├── docker/
│   ├── helm/
│   └── kubernetes/
│
├── scripts/
│   ├── build/
│   ├── database/
│   ├── testing/
│   └── deployment/
│
├── docs/
│   ├── architecture/
│   ├── adr/
│   ├── modules/
│   ├── api/
│   ├── business/
│   ├── security/
│   └── deployment/
│
└── pipelines/
    ├── ci.yaml
    └── cd.yaml
```

## The four shared parts

| Part | Purpose | Contains | Never contains |
|---|---|---|---|
| `SharedKernel` | Pure primitives, independent of any technology | `Entity`, `AggregateRoot`, `ValueObject`, `Enumeration`, `IDomainEvent`, `IBusinessRule`, `Result`, `Error` | Packages, project references, business concepts of a module (`Money` of one module, `CustomerId`) |
| `BuildingBlocks.Application` | Reusable mechanisms of the use cases | CQRS contracts, the dispatcher contract, pipeline behaviors, validation, pagination, abstractions of identity, persistence, events, idempotency | EF Core, ASP.NET Core, brokers; business rules |
| `BuildingBlocks.Infrastructure` | Reusable technical implementations | Dispatcher, in-process bus, outbox and inbox, module context registration, converters, RabbitMQ, Valkey, OpenTelemetry, resilience | Anything a single module owns (its context, its repositories) |
| `BuildingBlocks.Presentation` | Reusable communication mechanisms | `IEndpoint`, route groups per version and audience, Problem Details, middleware, filters, JWT, OpenAPI, versioning, gRPC interceptors | Endpoints of a module; infrastructure |

## Reading the tree

- **One module = one bounded context**, with six projects. `Domain`, `Application`, `Infrastructure` and `Presentation`
  are the onion layers; `Contracts` is the only project other modules may reference; `Module` composes the four layers
  for the host. Details: [layers-and-dependencies.md](layers-and-dependencies.md) and [modules.md](modules.md).
- **Inside a layer, folders follow the business**, not technical kinds: the domain groups by aggregate (`Orders/`,
  `Returns/`), the application by aggregate and use case (`Features/Orders/Commands/CreateOrder/`), the presentation by
  version, audience, aggregate and use case (`Http/Endpoints/V1/Web/Orders/CreateOrder/`).
- **`Shared/` inside a module** is shared by that module's aggregates or audiences only (`Domain/Shared/ValueObjects`,
  `Http/Endpoints/V1/Shared`). Anything shared by several modules is a contract or a building block, never a copy.
- **Files in the tree are examples of names**, not a required list: `OrderNumber.cs`, `OrderPaymentInfo.cs`,
  `ReturnRepository.cs` exist when the model needs them.
- **`SharedKernel/Results` and `Errors`** hold the kit of the `csharp-result-pattern` skill: `Result.cs` declares `Result`
  and `Result<T>` together, so `ResultOfT.cs` is the place for `Result<T>` only if the kit is ever split, and a validation
  error is `Error.Validation(code, description, property)`, so `ValidationError.cs` stays empty unless a richer type is
  needed. `Error` and `ErrorType` sit in `Errors/` but keep the namespace `<Prefix>.SharedKernel.Results`, because every
  kit of the sibling skills takes one results namespace. Never create a second result or error type next to the kit.
- **`SharedKernel/Exceptions`** holds exceptions for programming errors and broken invariants only; expected failures are
  `Result` values. **`Specifications`** holds the base of the Specification pattern (`csharp-design-patterns`), and
  **`Guards`** thin argument checks beyond the built-in `ArgumentException.ThrowIfNullOrEmpty` family.
- **`Caching/Redis` and `Caching/Valkey`**: the server is Valkey only (`dotnet-redis-patterns`). `Redis/` holds the code
  of the RESP client (StackExchange.Redis: connection, keys, serialization), `Valkey/` the server-specific parts (health
  check, settings, the adapters of `IIdempotencyStore` and caching). Merge them when a project needs one folder.
- **`BuildingBlocks.Infrastructure` and `BuildingBlocks.Presentation`** are libraries on the Web SDK (the SDK the
  sibling kits expect); `Http/ProblemDetails` uses the namespace `...Http.Problems` so it does not hide the
  `ProblemDetails` type.
- **`Identity/Keycloak`** is one identity-provider adapter; Auth0 uses the kit of `dotnet-auth0` in
  `BuildingBlocks.Presentation/Http/Authentication`. Modules see only `ICurrentUser` and `IPermissionChecker`.
- **`Presentation/Messaging/Consumers`** are the broker adapters (driving adapters) that turn a message into a call; the
  logic of an integration event lives in `Application/Features/<Aggregate>/IntegrationEventHandlers`.
- **`contracts/`** at the root holds the exported public contracts reviewed on every change: the OpenAPI document of each
  version and audience and the JSON schemas of integration events.
- **`tests/Modules/<Module>/<Module>.ArchitectureTests`** holds rules specific to one module; the rules for every module
  live in `tests/Architecture`.

## What the scripts generate

| Script | Creates |
|---|---|
| `scaffold-solution.sh <dir> <Prefix>` | Root files (with the `.editorconfig` and `Directory.Build.*` of `csharp-coding-standards`), `SharedKernel` (with the `csharp-result-pattern` kit), the three building blocks, the host, `tests/Testing` (with the `dotnet-testing` kit), `tests/Architecture`, the unit and integration tests of the shared parts, and the `.slnx` |
| `add-module.sh <dir> <Module>` | The six projects of a module, registered in the solution, the host (`ModuleRegistration`, project reference) and the architecture tests |
| `create-sample.sh <dir>` | The solution plus the Orders and Catalog sample modules and their tests |

Folders without content (`deploy/`, `docs/adr/`, `contracts/events/`, `Grpc/`...) are created when the first file needs
them; the tree shows where they go.
