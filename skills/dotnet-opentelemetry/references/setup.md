# Setup

## Contents
- [What AddObservability configures](#what-addobservability-configures)
- [Packages](#packages)
- [Configuration and environment variables](#configuration-and-environment-variables)
- [Resource attributes](#resource-attributes)
- [Exporters, collectors and backends](#exporters-collectors-and-backends)
- [Local development](#local-development)
- [Worker services and console applications](#worker-services-and-console-applications)

## What AddObservability configures

`builder.AddObservability(...)` (`assets/code`) on any `IHostApplicationBuilder`:

| Area | Configuration |
|---|---|
| Console logs | JSON (default) or single-line text, UTC ISO 8601 timestamps, scopes included; always on |
| Log correlation | `ActivityTrackingOptions = TraceId \| SpanId \| ParentId`: every entry carries the current trace and span |
| Resource | `service.name`, `service.version` (informational version of the entry assembly), `service.instance.id` (a random identifier per process, the SDK default), `deployment.environment.name` |
| Traces | ASP.NET Core (health and metrics paths excluded), `HttpClient`, the application's sources; `ObservabilitySampler` (parent-based ratio; a random decision for untrusted incoming requests) |
| Incoming context | With `TrustRemoteBaggage = false`: `TraceParentOnlyPropagator` in DI and the W3C trace context propagator for OpenTelemetry, so only `traceparent` is accepted |
| Metrics | ASP.NET Core, `HttpClient`, `System.Runtime` (built into .NET 9+), the application's meters |
| Logs | OpenTelemetry log provider with the formatted message and scopes |
| Export | OTLP for all signals **only** when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (signal-specific endpoint variables alone do not enable it) |
| SDK diagnostics | `OpenTelemetryDiagnosticsLogger`: export failures as rate-limited console warnings |

The other default log providers stay registered (the `EventSource` provider feeds `dotnet-trace` and `dotnet-monitor`).

## Packages

```xml
<PackageReference Include="OpenTelemetry.Extensions.Hosting" Version="1.20.1" />
<PackageReference Include="OpenTelemetry.Exporter.OpenTelemetryProtocol" Version="1.20.1" />
<PackageReference Include="OpenTelemetry.Instrumentation.AspNetCore" Version="1.20.2" />
<PackageReference Include="OpenTelemetry.Instrumentation.Http" Version="1.20.2" />
```

All Apache-2.0. **Do not upgrade to 1.21.x on `net10.0`**: `OpenTelemetry.Api` 1.21.0 depends on
`System.Diagnostics.DiagnosticSource` 11.0.0 for `net10.0`, a .NET 11 package. The 1.20.x line depends only on the
10.x runtime and `Microsoft.Extensions.*` 10.0.0. Check with `dotnet list package --include-transitive` that no 11.x
package appears ([libraries.md](libraries.md)).

## Configuration and environment variables

The SDK reads the standard `OTEL_*` variables from `IConfiguration` (environment variables, `appsettings.json`):

| Variable | Purpose | Recommendation |
|---|---|---|
| `OTEL_SERVICE_NAME` | `service.name` | Set per deployment; stable across versions |
| `OTEL_RESOURCE_ATTRIBUTES` | Extra resource attributes (`service.namespace=shop,deployment.environment.name=staging`) | Team, namespace, region |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Collector address; **enables export** in this kit | Only where a collector runs |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `grpc` (default, port 4317) or `http/protobuf` (4318) | `http/protobuf` through proxies that do not carry HTTP/2 |
| `OTEL_EXPORTER_OTLP_TIMEOUT` | Export timeout in milliseconds (default 10000) | `2000`–`5000`: bounds the final flush when the collector is unreachable |
| `OTEL_EXPORTER_OTLP_HEADERS` | Authentication headers for a remote collector | From the secret store, never from the repository |
| `OTEL_SDK_DISABLED` | Disables the SDK | Emergency switch; console logs keep working |

The kit's own options, section `Observability`:

```json
{
  "Observability": {
    "ConsoleFormat": "Json",
    "SampleRatio": 0.2,
    "TrustRemoteSampling": false,
    "TrustRemoteBaggage": false
  },
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning", "System.Net.Http.HttpClient": "Warning" }
  }
}
```

## Resource attributes

- `service.name` identifies the service in every backend; `service.version` comes from `<InformationalVersion>` (set it
  in CI to the release version and commit).
- `service.instance.id` is a new identifier per process, so replicas never collide, even on the same host;
  `deployment.environment.name` follows the current semantic conventions (it replaced `deployment.environment`).
- Containers: the OpenTelemetry Collector's resource detection processors add host, container and orchestrator
  attributes; keep the application's list short.

## Exporters, collectors and backends

- Export **OTLP to an OpenTelemetry Collector** (Apache-2.0) next to the service (sidecar, daemon set or host agent),
  never directly to every backend: the collector batches, retries, filters, does tail sampling and switches backends
  without redeploying the application.
- Backends under permissive licenses: Jaeger (traces), Prometheus (metrics), OpenSearch (logs and traces), all
  Apache-2.0. Grafana, Loki and Tempo are AGPL-3.0 and Elasticsearch is not under a permissive license: outside this
  skill set's license policy for software you run; managed services are a separate decision.
- Prometheus scraping instead of OTLP push: the collector's Prometheus exporter, rather than an in-process scraping
  endpoint package (the in-process exporter for ASP.NET Core is still a pre-release).

## Local development

The standalone .NET Aspire dashboard (MIT) receives OTLP and shows logs, traces and metrics:

```bash
docker run --rm -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard:13.6
```

Then `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317` for the service. Without it, the console still shows every log
with its `TraceId` (`ConsoleFormat: Simple` reads better in a terminal).

## Worker services and console applications

`AddObservability` extends `IHostApplicationBuilder`, so `Host.CreateApplicationBuilder(args)` workers use it too. The kit
uses ASP.NET Core types, so a worker project adds `<FrameworkReference Include="Microsoft.AspNetCore.App" />` (and the
usings the Web SDK provides implicitly). The ASP.NET Core instrumentation has nothing to record there; each unit of work
(message, job run) starts its own span from an `ActivitySource`, continuing the producer's context when the message
carries one
([propagation-data.md](propagation-data.md#messages-queues-and-outbox-rows)).
