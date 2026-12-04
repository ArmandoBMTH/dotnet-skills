---
name: dotnet-opentelemetry
description: Designs, implements and reviews observability with OpenTelemetry in ASP.NET Core 10 / C# 14 - logs, traces and metrics correlated by the W3C trace context (traceparent) from the browser through APIs, HttpClient calls, SQL Server and PostgreSQL commands, Redis-compatible caches and queued messages to background consumers; trace ids in every log line and error response; JSON console logs that keep working when no OpenTelemetry collector is configured or reachable (containers and services); OTLP export with bounded queues and visible failures; sampling (head, untrusted remote parents, logs); efficient logging (LoggerMessage, CA1873, levels, volume, disk); redaction and security; built-in .NET 10 meters; package versions pinned for net10.0; in-memory tests. Ships verified reusable code, a sample with a browser client, tests and an audit script. Use whenever a .NET service writes logs, needs tracing or metrics, or when correlating a request across systems.
when_to_use: Trigger on "observability", "OpenTelemetry", "OTel", "OTLP", "collector", "tracing", "distributed tracing", "trace id", "TraceId", "span id", "Activity.Current", "ActivitySource", "traceparent", "correlation id", "W3C trace context", "logging", "structured logging", "JSON logs", "log format", "ILogger", "LoggerMessage", "log levels", "too many logs", "log performance", "OpenTelemetry metrics", "Meter", "Prometheus", "Jaeger", "Aspire dashboard", "trace sampling", "baggage", "propagation", "logs not exported", "collector down", "Server-Timing", "telemetry".
argument-hint: "[Program.cs, logging code, a service to instrument, or a correlation question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: OpenTelemetry specification and semantic conventions, W3C Trace Context, OTLP
---

# Observability with OpenTelemetry in .NET 10

Goal: one **trace identifier** follows every request from the browser to the last database command and queued message,
appears in **every log line** and in error responses, and the service **always writes its logs** (as structured JSON on
the console) whether or not an OpenTelemetry collector is configured, reachable or healthy, at a CPU, memory and disk
cost that is measured and bounded.

Arguments received: $ARGUMENTS

## Principles

1. **The W3C trace context is the correlation identifier.** Use `Activity` (`TraceId`, `SpanId`, `traceparent`); never
   invent a separate correlation id ([references/trace-context.md](references/trace-context.md)).
2. **Console logs are the floor, OTLP is an addition.** Logs go to stdout as one JSON object per line in every
   environment; the OTLP exporter is added only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set, and its failures never affect
   requests ([references/resilience-and-cost.md](references/resilience-and-cost.md)).
3. **Every log entry carries `TraceId` and `SpanId`**, including logs written outside OpenTelemetry and in background
   consumers.
4. **Context crosses every boundary.** HTTP does it by itself; messages, queues, outbox rows and Valkey stream jobs
   carry `traceparent` in their fields (fan-out broadcasts, such as the server-sent events backplane and cache
   invalidations, do not: one entry serves many unrelated requests) ([references/propagation-http.md](references/propagation-http.md),
   [references/propagation-data.md](references/propagation-data.md)).
5. **Logs are structured and cheap.** `[LoggerMessage]` source generation, message templates, no interpolation, the
   right level ([references/logging.md](references/logging.md)).
6. **Pin versions for `net10.0`.** OpenTelemetry 1.21.0 requires `System.Diagnostics.DiagnosticSource` 11.0.0; stay on
   the 1.20.x line ([references/libraries.md](references/libraries.md)).
7. **Sampling and incoming context are deliberate.** Parent-based head sampling; internet clients decide neither by their
   flag nor by the trace id they choose, and their `tracestate` and `baggage` are dropped; logs are not dropped with
   unsampled traces.
8. **Telemetry is data that leaves the process.** No secrets or personal data in logs, span attributes or baggage
   ([references/security.md](references/security.md)).

## Workflow

- [ ] 1. **Install the kit**: `bash ${CLAUDE_SKILL_DIR}/scripts/install-observability-kit.sh <project> <namespace>`.
- [ ] 2. **Register**: `builder.AddObservability(options => { options.ActivitySources.Add(...); options.Meters.Add(...); })`
      ([references/setup.md](references/setup.md)).
- [ ] 3. **Configure by environment**: `OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT` (only where a collector
      exists), `OTEL_EXPORTER_OTLP_TIMEOUT=2000`, `Observability:SampleRatio`, and on internet-facing services
      `Observability:TrustRemoteSampling=false` and `Observability:TrustRemoteBaggage=false`; log levels per category.
- [ ] 4. **Instrument data access**: SQL Server (`AddSqlClientInstrumentation`), PostgreSQL (`AddNpgsql`), Redis commands
      (optional beta package), and `MessageTraceContext` for messages.
- [ ] 5. **Own spans and metrics**: one static `ActivitySource` and `Meter` per component; spans around business
      operations; low-cardinality tags ([references/metrics.md](references/metrics.md)).
- [ ] 6. **Logs**: `[LoggerMessage]` methods, levels by audience, no personal data.
- [ ] 7. **Frontend**: send `traceparent` from the browser, show the trace identifier to users on errors, read
      `Server-Timing`.
- [ ] 8. **Tests**: correlation, propagation and resilience with in-memory exporters
      ([references/testing.md](references/testing.md)).
- [ ] 9. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-observability.sh <path>`.

## Example

```csharp
builder.AddObservability(options =>
{
    options.ActivitySources.Add(OrderTelemetry.Name);
    options.Meters.Add(OrderTelemetry.Name);
});

public static partial class OrderTelemetry
{
    public const string Name = "Sample.Orders";
    public static readonly ActivitySource Source = new(Name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Shipment of order {OrderId} requested; {Reserved} items reserved")]
    internal static partial void ShipmentRequested(ILogger logger, Guid orderId, int reserved);
}

// In the endpoint:
using Activity? activity = OrderTelemetry.Source.StartActivity("request shipment");
activity?.SetTag("order.id", orderId);
OrderTelemetry.ShipmentRequested(logger, orderId, reservation.Items);
```

Console output of the sample, one line per entry (verified, wrapped here; `EventId` is generated from the method name,
`ParentId` is the server span because the log is written inside the `request shipment` span):

```json
{"Timestamp":"2026-12-03T03:27:10.083Z","EventId":855467373,"LogLevel":"Information","Category":"Sample.Orders.Shipments",
 "Message":"Shipment of order 6f1c… requested; 3 items reserved","State":{"OrderId":"6f1c…","Reserved":3,"{OriginalFormat}":"…"},
 "Scopes":[{"SpanId":"751ec8397cd1ce1c","TraceId":"0af7651916cd43dd8448eb211c80319c","ParentId":"9cd28f9760095f36"},…]}
```

## Behavior verified on .NET 10

| Situation | Result |
|---|---|
| No `OTEL_EXPORTER_OTLP_ENDPOINT` | No exporter; JSON console logs with `TraceId`/`SpanId` |
| Collector refuses connections | Requests unaffected, every log printed, shutdown 0.1 s |
| Collector unreachable (packets dropped) | Requests unaffected, every log printed; shutdown 13.6 s with the default 10 s export timeout, 4.2 s with `OTEL_EXPORTER_OTLP_TIMEOUT=2000` |
| Export failures | Written once per minute as a warning on the console (`OpenTelemetryDiagnosticsLogger`), instead of silent |
| Disabled log level | `[LoggerMessage]`: 0 bytes, 4 ns per call; template: 104 bytes; interpolation: 88 bytes |
| `AddTraceBasedSampler` with 50 % trace sampling | Half of the console logs disappear too |
| Ratio sampler with a client that chooses low trace ids | Recorded 1000 of 1000 times at ratio 0.01; `TrustRemoteSampling = false` decides incoming requests at random, while consumers follow their producer |
| Client `tracestate` and `baggage` | Forwarded to every downstream call by default; dropped with `TrustRemoteBaggage = false` (the `traceparent` still continues) |

## What not to do

- A `Guid` "correlation id" header next to `traceparent`, or `HttpContext.TraceIdentifier` as the id users quote.
- String interpolation or concatenation in log calls; logging inside hot loops at `Information`.
- Making console logs depend on the collector, or removing them because OTLP is configured, without another guaranteed
  path.
- `UseOtlpExporter()` without an endpoint: it exports to `localhost:4317` forever.
- OpenTelemetry 1.21.x on `net10.0` (pulls `System.Diagnostics.DiagnosticSource` 11.0.0).
- `AlwaysOnSampler` or a trusted remote sampling flag on internet-facing services.
- Trace identifiers in SQL text (comments, tags): every value creates a new query plan or prepared statement.
- Personal data, tokens or connection strings in logs, span attributes, metric tags or baggage; user or order ids as
  metric tags.
- `new ActivitySource(...)` or `new Meter(...)` per request; activities that are never disposed.
- Writing log files inside containers; unbounded files on servers.

## Related skills

- `dotnet-problem-details`: `traceId` in Problem Details responses to clients that accept JSON (the full `traceparent` of
  the server span).
- `csharp-result-pattern`: expected failures logged at `Information` or `Warning`, never `Error`.
- `dotnet-redis-patterns`: Valkey connection and key naming; [references/propagation-data.md](references/propagation-data.md)
  shows `traceparent` in Streams entries and Pub/Sub payloads.
- `dotnet-server-sent-events`: streams, backplane and the metrics `SseMetrics` publishes.
- `entity-framework-core`: SQL Server and PostgreSQL providers whose commands are traced; query tags.
- `dotnet-owasp-security`: logging and monitoring (A09), no sensitive data in telemetry, CORS.
- `dotnet-input-validation`: incoming `traceparent` and `baggage` are untrusted input.
- `dotnet-auth0`: log the user (`sub`) and client identifiers, never tokens or `Authorization` headers.
- `csharp-design-patterns`: Outbox rows that carry the trace context (`TraceParent` column).
- `dotnet-resilience`: the `Polly` meter (`resilience.polly.*`: retries, timeouts, open circuits) and its logs; register
  it with `options.Meters.Add("Polly")`.
- `dotnet-testing`: what to test; `csharp-coding-standards`: `[LoggerMessage]` and conventions;
  `csharp-algorithm-complexity`: measuring logging and telemetry cost.
- `dotnet-clean-architecture`: the observability building block of a modular monolith; traces across modules and the
  outbox.

## References

- [references/setup.md](references/setup.md) — packages, `AddObservability`, resources, exporters, environment variables, collectors and backends.
- [references/trace-context.md](references/trace-context.md) — `traceparent`, `TraceId` vs `Activity.Id` vs `TraceIdentifier`, sampling, baggage, links.
- [references/logging.md](references/logging.md) — JSON console format, levels, `[LoggerMessage]`, scopes, sampling and buffering, redaction, containers and services.
- [references/propagation-http.md](references/propagation-http.md) — browser to API, API to API, third parties, CORS, `Server-Timing`.
- [references/propagation-data.md](references/propagation-data.md) — SQL Server, PostgreSQL, EF Core, Redis commands, messages, outbox rows.
- [references/metrics.md](references/metrics.md) — built-in meters, custom meters, naming, cardinality.
- [references/resilience-and-cost.md](references/resilience-and-cost.md) — collector failures, timeouts, queues, CPU, memory and disk.
- [references/security.md](references/security.md) — sensitive data, untrusted context, exporter security.
- [references/testing.md](references/testing.md) — in-memory exporters, fake logger, process-wide listeners.
- [references/libraries.md](references/libraries.md) — packages, versions, licenses, backends.
- [references/sources.md](references/sources.md) — sources and the behavior verified by running code.

## Scripts and assets

| Path | Purpose |
|---|---|
| `scripts/install-observability-kit.sh <dest> <ns> [--tests] [--force]` | Copies the kit with your namespace; with `--tests`, only its tests |
| `scripts/audit-observability.sh <path> [--strict]` | Finds interpolated logs, custom correlation ids, per-call sources, undisposed activities, sensitive placeholders, 1.21+ packages and other risks (rules OBS001–OBS012) |
| `assets/code` | `AddObservability` and its options, `ObservabilitySampler` and `RandomRatioSampler`, `TraceParentOnlyPropagator`, `OpenTelemetryDiagnosticsLogger` and `DiagnosticsThrottle`, `MessageTraceContext`, `UseServerTimingTraceparent()` |
| `assets/sample` | An order API that calls another service over HTTP and queues work for a background consumer, all in one trace; a browser page that starts the trace |
| `assets/tests` | xUnit v3 tests of correlation, propagation, sampling and resilience (in memory, no Docker) |
