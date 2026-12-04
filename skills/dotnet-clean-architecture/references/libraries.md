# Libraries

Versions verified on nuget.org for `net10.0` (no 11.x Microsoft packages). Permissive licenses only; check every new
package with `check-licenses.sh` of `csharp-design-patterns`.

## In the template

| Package | Version | License | Project |
|---|---|---|---|
| `Microsoft.Extensions.DependencyInjection.Abstractions`, `Logging.Abstractions`, `Options` | 10.0.15 | MIT | BuildingBlocks.Application |
| `Microsoft.EntityFrameworkCore.Relational` | 10.0.15 | MIT | BuildingBlocks.Infrastructure |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 | PostgreSQL | BuildingBlocks.Infrastructure |
| `EFCore.NamingConventions` | 10.0.1 | Apache-2.0 | BuildingBlocks.Infrastructure |
| `Microsoft.EntityFrameworkCore.Design` | 10.0.15 | MIT | Host (tools only, `PrivateAssets=all`) |
| `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | 10.0.15 | MIT | Module infrastructure |
| `Microsoft.AspNetCore.OpenApi` | 10.0.15 | MIT | BuildingBlocks.Presentation |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.0.15 | MIT | Host |
| `Scrutor` | 7.0.0 | MIT | Module application (handler scanning) |
| `xunit.v3`, `xunit.v3.extensibility.core` | 4.0.3 | Apache-2.0 | Tests, tests/Testing |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | tests/Testing |
| `Microsoft.Extensions.TimeProvider.Testing` | 10.11.1 | MIT | Tests |
| `Testcontainers.PostgreSql` | 4.17.0 | MIT | tests/Testing, integration tests |
| `Respawn` | 7.0.0 | Apache-2.0 | tests/Testing |
| `Npgsql` | 10.0.4 | PostgreSQL | tests/Testing |
| `NSubstitute` | 6.2.0 | BSD-3-Clause | Tests, when a hand-written fake is not practical |

## For the other folders of the tree

| Package | Version | License | Where |
|---|---|---|---|
| `RabbitMQ.Client` | 7.3.0 | Apache-2.0 or MPL-2.0 (choose Apache-2.0) | `BuildingBlocks.Infrastructure/Messaging/RabbitMQ` |
| `StackExchange.Redis` | 3.5.0 | MIT | `Caching/Redis`, `Caching/Valkey` (`dotnet-redis-patterns`) |
| `Microsoft.Extensions.Http.Resilience` | 10.11.1 | MIT | `Resilience` (`dotnet-resilience`) |
| OpenTelemetry packages | 1.20.x | Apache-2.0 | `Observability` (`dotnet-opentelemetry`, which pins the line for `net10.0`) |
| `Keycloak.AuthServices.Authentication` | 3.0.0 | MIT | `Identity/Keycloak`, optional (plain JwtBearer also works) |
| `Grpc.AspNetCore` | 2.85.0 | Apache-2.0 | `Grpc/` |
| `ModelContextProtocol.AspNetCore` | 2.4.0 | Apache-2.0 | `Mcp/` |
| `Asp.Versioning.Http`, `Asp.Versioning.Mvc.ApiExplorer` | 10.2.3, 10.2.1 | MIT | Only for query or header versioning; URL versioning needs none |
| `Microsoft.Extensions.ApiDescription.Server` | 10.0.15 | MIT | Host, to export OpenAPI documents at build time |
| `TngTech.ArchUnitNET.xUnitV3` | 0.13.5 | Apache-2.0 | Optional type-level architecture rules |
| `FluentValidation` | 12.2.0 | Apache-2.0 | Optional validators through `dotnet-input-validation` |

## Not used

| Package | Why | Instead |
|---|---|---|
| `MediatR` 13+ | Commercial license | `IDispatcher` and pipeline behaviors |
| `MassTransit` 9+ | Commercial license | Outbox, inbox, `IEventBus` over the in-process bus or RabbitMQ.Client |
| `AutoMapper` 15+ | Commercial license | Explicit mapping in endpoints and handlers |
| `FluentAssertions` 8+ | Commercial license | xUnit `Assert` (or Shouldly, AwesomeAssertions) |
| `NetArchTest.Rules` 1.3.2 | Unmaintained since 2021 | Reflection-based tests, ArchUnitNET |
| `Microsoft.EntityFrameworkCore.InMemory` for tests | Not a relational database | Testcontainers (`dotnet-testing`) |
