# Sources

Documentation, specifications and package metadata consulted (December 2026), plus the behavior verified by running the
kit, the sample and small experiments with the .NET 10 SDK (10.0.404, runtime 10.0.15).

## Specifications

- [W3C Trace Context](https://www.w3.org/TR/trace-context/) (Recommendation: `traceparent`, `tracestate`) and
  [Trace Context Level 2](https://www.w3.org/TR/trace-context-2/) (Candidate Recommendation Draft; no `traceresponse`).
- [W3C Baggage](https://www.w3.org/TR/baggage/).
- [OpenTelemetry specification](https://opentelemetry.io/docs/specs/otel/), [semantic conventions](https://opentelemetry.io/docs/specs/semconv/)
  (HTTP, database, messaging, `deployment.environment.name`) and
  [SDK environment variables](https://opentelemetry.io/docs/specs/otel/configuration/sdk-environment-variables/).
- [Server-Timing](https://www.w3.org/TR/server-timing/) and the
  [OpenTelemetry JavaScript document-load instrumentation](https://github.com/open-telemetry/opentelemetry-js-contrib/tree/main/packages/instrumentation-document-load).

## .NET and OpenTelemetry .NET

- [OpenTelemetry .NET](https://github.com/open-telemetry/opentelemetry-dotnet) and
  [contrib instrumentations](https://github.com/open-telemetry/opentelemetry-dotnet-contrib) (SqlClient: `CONTEXT_INFO`
  propagation and its caveats; StackExchangeRedis: resolving the multiplexer from the service provider).
- [.NET observability with OpenTelemetry](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/observability-with-otel),
  [built-in metrics](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/built-in-metrics),
  [compile-time logging source generation](https://learn.microsoft.com/en-us/dotnet/core/extensions/logger-message-generator),
  [console log formatting](https://learn.microsoft.com/en-us/dotnet/core/extensions/console-log-formatter),
  [log sampling](https://learn.microsoft.com/en-us/dotnet/core/extensions/log-sampling),
  [log buffering](https://learn.microsoft.com/en-us/dotnet/core/extensions/log-buffering),
  [data redaction](https://learn.microsoft.com/en-us/dotnet/core/extensions/data-redaction).
- [CA1873](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1873).
- [.NET Aspire service defaults (OTLP exporter only when the endpoint is set)](https://learn.microsoft.com/en-us/dotnet/aspire/fundamentals/service-defaults)
  and the [standalone Aspire dashboard](https://learn.microsoft.com/en-us/dotnet/aspire/fundamentals/dashboard/standalone).
- Package metadata (`.nuspec`) of every version listed in [libraries.md](libraries.md), from nuget.org.

## Verified by running code

| Fact | Where it is used |
|---|---|
| `OpenTelemetry.Api` 1.21.0 depends on `System.Diagnostics.DiagnosticSource` 11.0.0 for `net10.0`; the 1.20.x line resolves no 11.x package | [libraries.md](libraries.md) |
| JSON console entries carry `TraceId`, `SpanId` and `ParentId` scopes; an incoming `traceparent` is continued by the server span and its logs | [logging.md](logging.md#the-json-console-format), [trace-context.md](trace-context.md#the-identifiers) |
| `HttpClient` sends `traceparent` and `baggage` to the next service; the no-output propagator stops `baggage` but the OpenTelemetry `HttpClient` instrumentation still injects `traceparent`, even for requests its filter excludes | [propagation-http.md](propagation-http.md#third-party-services) |
| Meters published by ASP.NET Core 10: Hosting, Kestrel, Routing, MemoryPool, `System.Net.Http`, `System.Runtime` | [metrics.md](metrics.md#built-in-meters) |
| Collector not configured, refusing or unreachable: requests unaffected and all 52 logs printed; shutdown 0.1 s (refused), 13.6 s (unreachable, default timeout), 4.2 s (timeout 2000 ms) | [resilience-and-cost.md](resilience-and-cost.md#when-the-collector-is-missing-down-or-slow) |
| Export failures appear as one console warning per minute through `OpenTelemetryDiagnosticsLogger` | [resilience-and-cost.md](resilience-and-cost.md#making-export-failures-visible) |
| Allocation and time per log call: interpolation 157 B / 285 ns, template 104 B / 89 ns, `[LoggerMessage]` 112 B / 135 ns enabled; disabled: 88 B, 104 B and 0 B / 4 ns | [logging.md](logging.md#writing-log-entries-efficiently) |
| `AddTraceBasedSampler` with 50 % trace sampling printed 10 of 20 console logs | [logging.md](logging.md#log-sampling-and-buffering) |
| Batch export defaults: queue 2048, batch 512, every 5000 ms, for logs and traces | [resilience-and-cost.md](resilience-and-cost.md#memory) |
| `TraceIdRatioBasedSampler` at 0.01 recorded 1000 of 1000 remote parents whose trace ids start with `0000000000000001`; `ObservabilitySampler` with `TrustRemoteSampling = false` records at most a few percent of them, at ratio 0 none, at ratio 1 all; trusted parents with flag `01` are always recorded | [trace-context.md](trace-context.md#sampling) |
| The final OTLP flush runs when the service provider is disposed: with `ShutdownTimeout` 1 s and a 4 s export timeout to an unreachable collector, stopping took 0 s and disposing 9 s | [resilience-and-cost.md](resilience-and-cost.md#shutdown) |
| A dropped root span is returned unrecorded (not `null`); only a child of a dropped span or an unlistened source gives `null` | [trace-context.md](trace-context.md#spans-of-your-own) |
| By default the `tracestate` and `baggage` of an incoming request reach the next service unchanged; with `TraceParentOnlyPropagator` in DI **and** `Sdk.SetDefaultTextMapPropagator(new TraceContextPropagator())` only `traceparent` continues (either one alone is not enough), and baggage the application adds still propagates | [trace-context.md](trace-context.md#baggage) |
| A random decision for every remote parent broke traces: at ratio 0.5, 100 of 200 producer and consumer pairs disagreed; deciding at random only for server spans keeps consumers with their producer | [trace-context.md](trace-context.md#sampling) |
| With `TestServer`, the response can arrive before the server span is exported (an immediate assertion failed 2 times in 27 runs); the tests wait with a deadline | [testing.md](testing.md#capturing-spans-and-logs) |
| A queued message processed by a background consumer continues the request's trace in its span and logs | [propagation-data.md](propagation-data.md#messages-queues-and-outbox-rows) |
| Tracer providers of parallel tests see each other's spans and combine sampling decisions | [testing.md](testing.md#listeners-are-process-wide) |
| `AddEventLog` is Windows-only (CA1416); `AddNpgsql` needs `using Npgsql`; every API in the references compiles with the pinned packages | [logging.md](logging.md), [propagation-data.md](propagation-data.md) |
| The tests of `assets/tests` pass (24, three consecutive runs; earlier versions also 25 runs under CPU load; no Docker); breaking the code on purpose (trusting remote sampling, no activity tracking, no injection, tracing health checks, no Server-Timing, no throttling, a consumer that starts a new trace, either propagator registration missing, random sampling for consumers) fails the matching tests; every class builds with the analyzers of `csharp-coding-standards` and warnings as errors, including CA1873 | [SKILL.md](../SKILL.md) |
