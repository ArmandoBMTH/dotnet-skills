# Host, configuration and repository files

## Contents

- [The host](#the-host)
- [Configuration](#configuration)
- [Repository root files](#repository-root-files)
- [Containers, deployment and pipelines](#containers-deployment-and-pipelines)
- [Documentation](#documentation)

## The host

The host composes; it holds no business code.

```csharp
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddPlatformServices();      // Bootstrap/ServiceRegistration.cs
WebApplication app = builder.Build();
app.UsePlatformMiddleware();        // Bootstrap/MiddlewareRegistration.cs
app.MapPlatformEndpoints();         // Bootstrap/EndpointRegistration.cs
app.Run();
```

| File | Does |
|---|---|
| `Bootstrap/ModuleRegistration.cs` | The explicit list of modules (`new EnterprisePlatform.Modules.Orders.OrdersModule()`), maintained by `add-module.sh` between markers |
| `Bootstrap/ServiceRegistration.cs` | Building blocks, modules, strict JSON, authentication (JWT with claim names kept, RS256, one-minute skew), deny-by-default authorization, health checks, a 20-second shutdown timeout |
| `Bootstrap/MiddlewareRegistration.cs` | Exception handler (every environment), status code pages, HSTS outside development, authentication, authorization; add the security baseline of `dotnet-owasp-security` (forwarded headers, security headers, rate limiting, CORS) here |
| `Bootstrap/EndpointRegistration.cs` | `/health/live` and `/health/ready` (anonymous, check nothing shared), `/health/dependencies`, OpenAPI in development, every module |
| `Configuration/` | Typed options of the host (not of modules) and their validation |
| `Lifecycle/` | Startup checks and graceful shutdown hooks |
| `Health/` | Host-level health checks and response writers |

Register the 503 handler of `dotnet-resilience` before the catch-all handler of `dotnet-problem-details`, and observability
(`dotnet-opentelemetry`) first in `AddPlatformServices`, with the outbox activity source (`<Prefix>.Outbox`) among the
traced sources. The host references the infrastructure and presentation building
blocks and every module's `Module` project, nothing else of a module.

## Configuration

```json
{
  "ConnectionStrings": { "Database": "" },
  "Authentication": { "Schemes": { "Bearer": { "Authority": "", "ValidAudiences": [] } } },
  "Authorization": { "PermissionClaimType": "permissions" },
  "Modules": {
    "Orders": { "ConnectionStringName": "Database", "Outbox": { "PollingInterval": "00:00:02", "BatchSize": 50 } },
    "Catalog": { }
  }
}
```

- Each module reads `Modules:<Name>` (its `Module` options) and nothing of other modules.
- Secrets (connection strings, client secrets) come from user secrets in development and the platform's secret store
  elsewhere, never from `appsettings*.json`; `.env.example` documents the variable names only.
- `appsettings.Production.json` sets `AllowedHosts` to the real host names; the deployment's probes then send an
  allowed `Host` header (`httpGet.httpHeaders`), or they get 400 (`dotnet-resilience`, health probes).
- Validate options at startup (`ValidateOnStart`) so a wrong value stops the deployment, not the first request.

## Repository root files

| File | Content |
|---|---|
| `<Prefix>.slnx` | XML solution, the default of the .NET 10 SDK (`dotnet new sln`); solution folders mirror `src/` and `tests/` |
| `global.json` | SDK 10.0.100 with `rollForward: latestFeature`; `"test": { "runner": "Microsoft.Testing.Platform" }` for xUnit v3 (`dotnet-testing`) |
| `Directory.Build.props` / `.targets` | From `csharp-coding-standards`: `net10.0`, nullable, analyzers `latest-recommended`, warnings as errors, documentation file; test projects relaxed. Add the supply-chain settings of `dotnet-owasp-security` (`NuGetAudit`, lock files) |
| `Directory.Packages.props` | Central package management: one version per package, `net10.0` versions only (no 11.x Microsoft packages) |
| `NuGet.config` | `<clear />` and package source mapping (dependency confusion) |
| `.editorconfig` | From `csharp-coding-standards` |
| `.gitignore`, `.dockerignore`, `.env.example`, `README.md` | Build outputs and secrets out of the repository and the image |

## Containers, deployment and pipelines

- `src/Host/<Prefix>.Host/Dockerfile`: multi-stage (SDK 10.0 → ASP.NET 10.0), a restore layer from the project files only
  (`COPY --parents`, Dockerfile labs syntax) so it stays cached while code changes, non-root `$APP_UID`,
  port 8080. Build from the repository root.
- `deploy/docker`, `deploy/helm`, `deploy/kubernetes`: compose files for local dependencies (PostgreSQL 18, Valkey),
  charts and manifests with probes on `/health/live` and `/health/ready`, a 5-second `preStop` and a 30-second grace
  period (`dotnet-resilience`).
- `pipelines/ci.yaml`: restore (locked mode), build, `dotnet test` (unit and architecture without Docker; integration and
  functional with Docker), `audit-architecture.sh --strict`, the audits of the sibling skills, license check
  (`check-licenses.sh` of `csharp-design-patterns`), OpenAPI export diff, vulnerable packages.
- `pipelines/cd.yaml`: build the image once, apply each module's migrations, deploy.
- `scripts/{build,database,testing,deployment}`: thin wrappers the pipelines and developers share.

## Documentation

- `docs/architecture`: the context map (modules and their contracts), this layout, the dependency rules.
- `docs/adr`: one architecture decision record per decision (numbered, status, context, decision, consequences).
- `docs/modules/<module>.md`: purpose, ubiquitous language, public API, events published and consumed, schema.
- `docs/api`: how clients use the published OpenAPI documents; `docs/security`: threat model and permissions;
  `docs/business`: domain rules in the business's words; `docs/deployment`: runbooks.
