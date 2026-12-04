# Sources

Consulted in December 2026. All of the skill's code was compiled and run with the
.NET SDK 10.0.404, EF Core 10.0.15 (SQLite), Microsoft.Extensions.Http.Resilience 10.11.1,
Microsoft.Extensions.Caching.Hybrid 10.11.1 and Scrutor 7.0.0.

## Skill structure
- [Extend Claude with skills — Claude Code Docs](https://code.claude.com/docs/en/skills)
- [Skill authoring best practices — Claude Docs](https://platform.claude.com/docs/en/agents-and-tools/agent-skills/best-practices)

## Language and platform
- [What's new in C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14)
- [What's new in .NET 10](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/overview)
- [.NET architecture guides](https://dotnet.microsoft.com/learn/dotnet/architecture-guides) — official .NET application architecture guides.

## Dependency injection, Options and hosting
- [Dependency injection in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection)
- [Dependency injection guidelines](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection-guidelines) — captive dependencies, `IServiceScopeFactory`.
- [Keyed services](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection#keyed-services)
- [Options pattern in .NET](https://learn.microsoft.com/en-us/dotnet/core/extensions/options)
- [Background tasks with hosted services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services)
- [System.Threading.Channels](https://learn.microsoft.com/en-us/dotnet/core/extensions/channels)

## Data access
- [What's new in EF Core 10](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew) — named query filters, `ExecuteUpdate`.
- [Breaking changes in EF Core 10](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/breaking-changes)
- [Owned entity types](https://learn.microsoft.com/en-us/ef/core/modeling/owned-entities)
- [Interceptors](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors)
- [Testing without your production database system](https://learn.microsoft.com/en-us/ef/core/testing/testing-without-the-database) — official analysis of repositories and test doubles.

## Resilience and caching
- [Build resilient HTTP apps](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience) — `AddStandardResilienceHandler`.
- [Introduction to resilient app development](https://learn.microsoft.com/en-us/dotnet/core/resilience/)
- [HybridCache library in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid)
- [Handle errors in ASP.NET Core APIs (Problem Details)](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api)

## Cloud patterns (Azure Architecture Center)
- [Cloud design patterns](https://learn.microsoft.com/en-us/azure/architecture/patterns/) — official catalog.
- [CQRS pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/cqrs)
- [Circuit Breaker pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/circuit-breaker)
- [Retry pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/retry)
- [Cache-Aside pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/cache-aside)
- [Transactional Outbox pattern](https://learn.microsoft.com/en-us/azure/architecture/databases/guide/transactional-outbox-cosmos)

## Libraries mentioned
- [Scrutor](https://github.com/khellang/Scrutor) — scanning and decorators for `Microsoft.Extensions.DependencyInjection` (MIT).
- [Ardalis.Specification](https://github.com/ardalis/Specification) — Specification pattern for EF Core (MIT).
- [FluentValidation](https://github.com/FluentValidation/FluentValidation) — validation (Apache 2.0).
- [AutoMapper and MediatR Commercial Editions Launch Today — Jimmy Bogard](https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/) — license change of MediatR and AutoMapper.

## Licenses
- [SPDX License List](https://spdx.org/licenses/) — standard license identifiers.
- [NuGet: licenses in package metadata](https://learn.microsoft.com/en-us/nuget/reference/nuspec#license) — `licenseExpression` vs. license file.
- [NuGet API: registration](https://learn.microsoft.com/en-us/nuget/api/registration-base-url-resource) and [catalog](https://learn.microsoft.com/en-us/nuget/api/catalog-resource) — data source for `check-licenses.sh`.
- [AutoMapper and MediatR Licensing Update — Jimmy Bogard](https://www.jimmybogard.com/automapper-and-mediatr-licensing-update/)
- Per-version licenses verified directly on nuget.org and in the license files of
  each package (MediatR, AutoMapper, MassTransit, FluentAssertions, ImageSharp, QuestPDF,
  PDFsharp, EPPlus, Hangfire, Duende IdentityServer).

## Bibliography
- Gamma, Helm, Johnson, Vlissides. *Design Patterns: Elements of Reusable Object-Oriented Software* (1994) — GoF catalog.
- Fowler, M. *Patterns of Enterprise Application Architecture* (2002) — Repository, Unit of Work, Specification (with Evans).
- Evans, E. *Domain-Driven Design* (2003) — aggregates, domain events, specifications.
- [Refactoring.Guru — Design Patterns](https://refactoring.guru/design-patterns) — visual reference of the GoF patterns.
