# Libraries, versions and licenses

All packages are free for commercial use under permissive licenses, and every version listed targets `net10.0` without
pulling a Microsoft 11.x package (checked on NuGet; check again with `check-licenses.sh` of `csharp-design-patterns`
before upgrading).

## Kit

| Package | Version | License | Use |
|---|---|---|---|
| `Microsoft.Extensions.Http.Resilience` | 10.11.1 | MIT | Standard resilience and hedging handlers for `HttpClient` |
| `Microsoft.Extensions.Resilience` | 10.11.1 (transitive) | MIT | Dependency injection and telemetry enrichment of pipelines |
| `Polly.Core` | 8.9.1 | BSD-3-Clause | Strategies and pipelines, chaos strategies |
| `Polly.Extensions` | 8.9.1 | BSD-3-Clause | `AddResiliencePipeline`, telemetry, keyed services |
| `Polly.RateLimiting` | 8.9.1 | BSD-3-Clause | Concurrency and rate limiter strategies |
| `Microsoft.EntityFrameworkCore.Relational` | 10.0.15 | MIT | `SaveChangesOnceAsync`, execution strategies |

`Microsoft.Extensions.Resilience` 10.11.1 depends on Polly 8.4.2. Reference the three Polly packages at 8.9.1
explicitly: the later releases fix a deadlock in the scheduled task executor (8.6.6), stop the circuit breaker from
capturing the ambient `ExecutionContext` (8.8.1) and propagate the caller's cancellation in hedging and timeouts
(8.7.0).

## Sample and tests

| Package | Version | License | Use |
|---|---|---|---|
| `Npgsql.EntityFrameworkCore.PostgreSQL` / `Npgsql` | 10.0.4 | PostgreSQL | PostgreSQL provider, `NpgsqlRetryingExecutionStrategy` |
| `Microsoft.EntityFrameworkCore.SqlServer` | 10.0.15 | MIT | SQL Server provider (brings `Microsoft.Data.SqlClient` 6.1.7; `dotnet-testing` pins 6.1.8, the latest 6.1.x, directly) |
| `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | 10.0.15 | MIT | `AddDbContextCheck` |
| `Microsoft.EntityFrameworkCore.Sqlite` | 10.0.15 | MIT | Commit-fault tests |
| `StackExchange.Redis` | 3.5.0 | MIT | Valkey client |
| `Microsoft.Extensions.Caching.StackExchangeRedis` | 10.0.15 | MIT | Distributed cache over Valkey |
| `Microsoft.Extensions.Caching.Hybrid` | 10.11.1 | MIT | `HybridCache` |
| `xunit.v3` | 4.0.3 | Apache-2.0 | Tests on Microsoft.Testing.Platform |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | `WebApplicationFactory` |
| `Microsoft.Extensions.TimeProvider.Testing` | 10.11.1 | MIT | `FakeTimeProvider` |
| `Testcontainers.Toxiproxy`, `Testcontainers.PostgreSql` | 4.17.0 | MIT | The sample's API tests on PostgreSQL; network faults against real servers (Docker) |
| Toxiproxy image `ghcr.io/shopify/toxiproxy` | 2.12.0 | MIT | Fault-injecting TCP proxy |

## Not to use

| Package | Why | Instead |
|---|---|---|
| `Microsoft.Extensions.Http.Polly` | Built on the Polly v7 API; superseded by the resilience packages | `Microsoft.Extensions.Http.Resilience` |
| `Polly` 7.x APIs (`Policy.Handle`, `WaitAndRetryAsync`, `CircuitBreakerAsync`) | Legacy API; v8 pipelines are faster and allocate less | `Polly.Core` 8.x |
| `Microsoft.Extensions.Http.Resilience` / `Microsoft.Extensions.Resilience` 11.x | .NET 11 line | 10.11.1 |
| `Microsoft.Extensions.TimeProvider.Testing` 11.x | .NET 11 line | 10.11.1 |
| `Grpc.Net.ClientFactory` 2.63.0 or earlier with the resilience handlers | Fails at runtime | 2.64.0 or later |
| Redis 7.4+ or 8 server images | Not permissively licensed | Valkey |
