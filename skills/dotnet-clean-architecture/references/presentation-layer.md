# Presentation layer

## Contents

- [HTTP endpoints](#http-endpoints)
- [Versions and audiences](#versions-and-audiences)
- [OpenAPI documents and contract review](#openapi-documents-and-contract-review)
- [Authorization per audience](#authorization-per-audience)
- [gRPC](#grpc)
- [Message consumers](#message-consumers)
- [Real time](#real-time)
- [MCP](#mcp)

## HTTP endpoints

One class per endpoint, in the folder of its version, audience, aggregate and use case, with its request and response
records:

```csharp
internal sealed class CreateOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapApiGroup(1, ApiAudience.Web, "orders", "Orders")
            .MapPost("/", HandleAsync)
            .WithName("CreateOrderV1Web");

    private static async Task<Results<Created<CreateOrderResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        CreateOrderRequest request,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        CreateOrderCommand command = new(
            request.ShippingAddress.Street, request.ShippingAddress.City, request.ShippingAddress.PostalCode,
            request.ShippingAddress.CountryCode, [.. request.Lines.Select(line => new CreateOrderLine(line.ProductId, line.Quantity))]);
        Result<CreateOrderResult> result = await dispatcher.SendAsync(command, cancellationToken);
        return result
            .Map(created => new CreateOrderResponse(created.OrderId, created.Total))
            .ToCreatedHttpResult(created => $"/api/v1/orders/{created.Id}");
    }
}
```

- The endpoint maps request → command and result → response explicitly, and answers with `ToHttpResult` /
  `ToCreatedHttpResult` (`csharp-result-pattern`): validation 400 with field errors, 404, 409, 422 and the rest as
  Problem Details with `errorCodes` (`dotnet-problem-details`).
- Endpoint classes, requests and responses are `internal`; `MapEndpointsOf(assembly)` maps every endpoint of the module.
- Route parameters bind by type (`{id}` with a `Guid` parameter): an invalid value is a 400, not a 404 of a route
  constraint (`dotnet-input-validation`).
- Strict JSON (unknown members rejected) is configured once in the host.

## Versions and audiences

| Folder | Route | OpenAPI document | For |
|---|---|---|---|
| `Endpoints/V1/Shared` | `/api/v1/{resource}` | `v1-shared` | Every client |
| `Endpoints/V1/Web` | `/api/v1/web/{resource}` | `v1-web` | The web front end or its backend for frontend |
| `Endpoints/V1/Mobile` | `/api/v1/mobile/{resource}` | `v1-mobile` | The mobile apps (compact responses, `Synchronization/` for offline sync) |
| `Endpoints/V2/...` | `/api/v2/...` | `v2-*` | A breaking change only |

- A breaking change of a response or request creates the `V2` endpoint next to `V1`; both call the same command or query.
  Remove `V1` when its clients moved (watch the logs of its route).
- Additive changes (a new optional field) stay in the same version.
- An audience-specific endpoint can reuse a shared use case with its own response (`GetOrderSummary` for mobile reads the
  same query as `GetOrderById`), so each client's contract evolves on its own.
- URL versioning keeps routes, OpenAPI documents and gateway rules explicit without a versioning library. When query or
  header versioning is required, `Asp.Versioning.Http` (MIT) fits the same folders.

## OpenAPI documents and contract review

- `AddPresentationBuildingBlocks` registers one document per version and audience (`ApiDocuments`); route groups set the
  group name, so each endpoint lands in its document. In development they are served at `/openapi/{document}.json`.
- Export them at build time (`Microsoft.Extensions.ApiDescription.Server`, `OpenApiDocumentsDirectory`) into
  `contracts/openapi/v1/shared.json`, `web.json` and `mobile.json`; the pipeline fails when the exported files differ
  from the committed ones, so every contract change is reviewed (breaking-change tools such as `oasdiff`, Apache-2.0).
- Integration event schemas go to `contracts/events/<module>/` (JSON Schema per version) and are pinned by contract tests.

## Authorization per audience

- The host's fallback policy requires an authenticated caller; probes and public endpoints opt out explicitly.
- Each audience group can require its client (`dotnet-auth0`: `RequireClient(ApiClientKind.WebBackendForFrontend)` for
  `Web`, `MobileApp` for `Mobile`), and endpoint policies require permissions; the authorization behavior checks the
  permission again for requests that do not come from HTTP.
- `Http/Authorization` of the module holds its policies; `Http/Filters` its endpoint filters.

## gRPC

`Grpc/V1/Protos/*.proto` and `Grpc/V1/Services/*Service.cs` (Grpc.AspNetCore, Apache-2.0): services call the dispatcher
like endpoints and map `Result` errors to status codes (`InvalidArgument`, `NotFound`, `AlreadyExists`,
`FailedPrecondition`, `PermissionDenied`). The module's `MapEndpoints` maps them (`endpoints.MapGrpcService<T>()`);
shared interceptors live in `BuildingBlocks.Presentation/Grpc/Interceptors`. A breaking change is a new package version
(`orders.v2`).

## Message consumers

`Messaging/Consumers` holds broker adapters (RabbitMQ) that receive messages from outside the platform, validate the
envelope (`dotnet-input-validation`, messaging) and dispatch a command. Integration events between modules do not need
consumers: the event bus delivers them to `IEventHandler<T>`s.

## Real time

`Realtime/Hubs` (SignalR) or server-sent event streams (`dotnet-server-sent-events`, preferred for server-to-client
updates) with their message `Contracts/`. Updates come from integration or domain event handlers through an abstraction
of the application layer; streams authorize per user and never include data of other tenants.

## MCP

`Mcp/Tools`, `Resources` and `Prompts` expose use cases to AI agents through the Model Context Protocol
(ModelContextProtocol.AspNetCore, Apache-2.0). A tool is another adapter: it calls the dispatcher with the caller's
identity, so the authorization and validation behaviors apply; never give a tool broader rights than the user who runs
the agent, and describe tools in plain terms (their descriptions are part of a prompt).
