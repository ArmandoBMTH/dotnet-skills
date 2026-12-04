# Sources

## Architecture

- [Common web application architectures: Clean Architecture](https://learn.microsoft.com/en-us/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures) (Microsoft): dependency inversion between application core, infrastructure and UI.
- [The Clean Architecture](https://blog.cleancoder.com/uncle-bob/2012/08/13/the-clean-architecture.html) (Robert C. Martin): the dependency rule.
- [The Onion Architecture](https://jeffreypalermo.com/2008/07/the-onion-architecture-part-1/) (Jeffrey Palermo): domain at the center, infrastructure outside.
- [Modular Monolith with DDD](https://github.com/kgrzybek/modular-monolith-with-ddd) (Kamil Grzybek, MIT): modules with their own layers, module facades, integration events, outbox and inbox, architecture tests.
- [Domain events: design and implementation](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/domain-events-design-implementation) and [Designing a DDD-oriented microservice](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/ddd-oriented-microservice) (Microsoft): aggregates, domain events dispatched before commit, integration events.
- [Transactional outbox pattern](https://learn.microsoft.com/en-us/azure/architecture/databases/guide/transactional-outbox-cosmos) (Azure Architecture Center).

## Platform

- [Central Package Management](https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management) and [package source mapping](https://learn.microsoft.com/en-us/nuget/consume-packages/package-source-mapping).
- [dotnet sln and the .slnx format](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-sln).
- [Generate OpenAPI documents (multiple documents, build-time generation)](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0).
- [Route groups in Minimal APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/route-handlers?view=aspnetcore-10.0#route-groups).
- [Migrations history table](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/history-table) and [design-time context creation](https://learn.microsoft.com/en-us/ef/core/cli/dbcontext-creation).
- [Microsoft.Testing.Platform exit codes](https://aka.ms/testingplatform/exitcodes) (8: no test ran).
- Analyzer rules met while building the template: [CA1716](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1716), [CA1711](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1711), [CA1000](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1000), [IDE0005](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/ide0005).

## Libraries

- Licenses and versions read from nuget.org for `net10.0` ([libraries.md](libraries.md)); commercial licensing of MediatR, MassTransit, AutoMapper and FluentAssertions as recorded by `csharp-design-patterns` and `dotnet-testing`.

## Verified by running code

See [testing-and-enforcement.md](testing-and-enforcement.md#verified-behavior): .NET SDK 10.0.404, the scaffold, two
modules and the sample built with warnings as errors; 42 tests without Docker passing; the architecture tests and the
audit catching injected violations.
