# Libraries, versions and licenses

Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial software, checked per exact
version with `check-licenses.sh` of the `csharp-design-patterns` skill. `Microsoft.*` and `System.*` packages stay on
their **10.x** line.

Versions and dependencies read from the nuget.org `.nuspec` of each version, December 2026.

## Why the 1.20.x line

| Package | Version | `net10.0` dependencies |
|---|---|---|
| `OpenTelemetry.Api` | 1.21.0 | `System.Diagnostics.DiagnosticSource` **11.0.0** (.NET 11 line): **not allowed** |
| `OpenTelemetry.Api` | 1.20.1 | None beyond the 10.x runtime: allowed |

Every 1.20.x package below depends only on 10.x packages for `net10.0` (verified with `dotnet list package
--include-transitive`: no 11.x package resolved). Instrumentation packages declare `[1.20.1, 2.0.0)`; NuGet resolves the
lowest matching version, so the line stays at 1.20.x unless another reference pulls 1.21. Check after every update.

## Packages

| Package | Version | License | Use |
|---|---|---|---|
| `OpenTelemetry.Extensions.Hosting` | 1.20.1 | Apache-2.0 | `AddOpenTelemetry()`, providers in the host |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.20.1 | Apache-2.0 | OTLP exporter (gRPC and HTTP/protobuf) |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.20.2 | Apache-2.0 | Server spans and metrics |
| `OpenTelemetry.Instrumentation.Http` | 1.20.2 | Apache-2.0 | `HttpClient` spans and metrics |
| `OpenTelemetry.Instrumentation.SqlClient` | 1.20.2 | Apache-2.0 | SQL Server command spans |
| `Npgsql.OpenTelemetry` | 10.0.4 | PostgreSQL | PostgreSQL command spans (`AddNpgsql`) |
| `OpenTelemetry.Instrumentation.StackExchangeRedis` | 1.20.1-beta.1 | Apache-2.0 | Redis command spans (pre-release, optional) |
| `OpenTelemetry.Instrumentation.EntityFrameworkCore` | 1.20.2-beta.1 | Apache-2.0 | EF Core spans (pre-release, optional) |
| `Microsoft.Extensions.Telemetry` | 10.11.1 | MIT | Log sampling and global buffering |
| `Microsoft.AspNetCore.Diagnostics.Middleware` | 10.11.1 | MIT | Per-request log buffering |
| `Microsoft.Extensions.Compliance.Redaction` | 10.11.1 | MIT | Redactors for classified log values (with `Microsoft.Extensions.Telemetry` for `EnableRedaction` and the logging generator) |
| `OpenTelemetry.Exporter.InMemory` | 1.20.1 | Apache-2.0 | Tests |
| `Microsoft.Extensions.Diagnostics.Testing` | 10.11.1 | MIT | `FakeLogger`, `FakeLogCollector` |
| `xunit.v3` | 4.0.3 | Apache-2.0 | Tests |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | In-memory host for the sample's tests |
| `Microsoft.Extensions.Http.Resilience` | 10.11.1 | MIT | The sample's outbound client (standard handler, `Polly` meter); applications pin `Polly.Core` and `Polly.Extensions` 8.9.1 as in `dotnet-resilience` |
| `Microsoft.Extensions.TimeProvider.Testing` | 10.11.1 | MIT | `FakeTimeProvider` for the diagnostics throttle |

Not needed on .NET 10: `OpenTelemetry.Instrumentation.Runtime` (the `System.Runtime` meter is built in) and the
`System.Diagnostics.DiagnosticSource` package (part of the runtime).

## Infrastructure

| Component | License | Use |
|---|---|---|
| OpenTelemetry Collector (core and contrib distributions) | Apache-2.0 | Receives OTLP, batches, retries, samples, routes |
| Jaeger | Apache-2.0 | Trace storage and UI |
| Prometheus | Apache-2.0 | Metrics |
| OpenSearch | Apache-2.0 | Logs and traces |
| .NET Aspire dashboard (`mcr.microsoft.com/dotnet/aspire-dashboard`) | MIT | Local development |
| Grafana, Loki, Tempo | AGPL-3.0 | Outside the permissive policy for software you run |
| Elasticsearch | Not permissive (Elastic License, SSPL, AGPL options) | Outside the policy |

## Not allowed or discouraged

| Package | Reason | Instead |
|---|---|---|
| `OpenTelemetry*` 1.21.x on `net10.0` | Pulls `System.Diagnostics.DiagnosticSource` 11.0.0 | 1.20.x |
| `Microsoft.Extensions.*` 11.x | .NET 11 line | 10.x |
| Commercial APM agents and SDKs | License policy; vendor lock-in | OpenTelemetry with OTLP |
