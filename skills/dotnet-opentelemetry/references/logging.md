# Logging

## Contents
- [Where logs go](#where-logs-go)
- [The JSON console format](#the-json-console-format)
- [Writing log entries efficiently](#writing-log-entries-efficiently)
- [Levels](#levels)
- [Scopes and exceptions](#scopes-and-exceptions)
- [Log sampling and buffering](#log-sampling-and-buffering)
- [Redaction](#redaction)
- [Volume, CPU and disk](#volume-cpu-and-disk)
- [Containers, services and virtual machines](#containers-services-and-virtual-machines)

## Where logs go

```text
ILogger → console provider (always) ──────────────→ stdout → container runtime / journald / service manager
        → OpenTelemetry provider (when exporting) → batch queue → OTLP → collector → log backend
        → EventSource provider ───────────────────→ dotnet-trace, dotnet-monitor (on demand)
```

The console path has no network dependency, so logs survive a missing, misconfigured or unreachable collector. When both
paths reach the same backend (the platform collects stdout **and** the service exports OTLP logs), keep one: either raise
the console level for production (`Logging:Console:LogLevel:Default = Warning`) or let the platform collect stdout and
do not export OTLP logs. Never remove the console without another path that does not depend on the collector.

## The JSON console format

`ConsoleFormat: Json` writes one object per line (verified on .NET 10):

| Field | Content |
|---|---|
| `Timestamp` | UTC, ISO 8601 with milliseconds |
| `EventId`, `LogLevel`, `Category` | Event, level and logger category |
| `Message` | The rendered message |
| `State` | Each template value as its own field, plus `{OriginalFormat}` (the template): searchable without parsing the message |
| `Scopes` | `TraceId`, `SpanId`, `ParentId`, request path and id, and any `BeginScope` values |
| `Exception` | The exception text, when there is one |

One line per entry is what log shippers expect; indented JSON breaks them. `ConsoleFormat: Simple` (single line, scopes
included) is for local terminals.

## Writing log entries efficiently

Measured on .NET 10 (1,000,000 calls, a provider that reads the values as exporters do):

| Call | Level enabled | Level disabled |
|---|---|---|
| `logger.LogInformation($"Order {id} total {total} status {status}")` | 157 B, 285 ns | 88 B, 52 ns |
| `logger.LogInformation("Order {OrderId} total {Total} status {Status}", id, total, status)` | 104 B, 89 ns | 104 B, 76 ns |
| `[LoggerMessage]` source-generated method | 112 B, 135 ns | **0 B, 4 ns** |

- **`[LoggerMessage]`** for every log in application code: no work at all when the level is disabled, named
  parameters, compile-time checks of the template.
- **Never interpolate or concatenate**: the string is built even when the level is disabled, and the values are lost as
  fields (the message becomes free text).
- **Templates use PascalCase names** (`{OrderId}`), the same name for the same concept everywhere.
- **CA1873** (.NET 10 analyzer) flags arguments that are expensive to evaluate when the log may be disabled; compute them
  inside `if (logger.IsEnabled(level))`.

```csharp
internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Inventory could not reserve order {OrderId}: status {StatusCode}")]
    internal static partial void ReservationFailed(ILogger logger, Guid orderId, int statusCode);
}
```

## Levels

| Level | For | Production default |
|---|---|---|
| `Trace`, `Debug` | Developers diagnosing a component | Off; enable per category when needed |
| `Information` | Business events and request summaries a person reads | On for the application's categories |
| `Warning` | Something unexpected that the system handled (a retry, a fallback, input rejected from another system) | On |
| `Error` | An operation failed and someone may need to act | On |
| `Critical` | The service cannot continue | On |

- Framework categories (`Microsoft.AspNetCore`, `System.Net.Http.HttpClient`, `Microsoft.EntityFrameworkCore`) at
  `Warning`: their `Information` entries duplicate what the spans already record.
- One entry per event, not per step of a loop; aggregate counts in metrics.
- Expected business failures (validation, not found, conflict) are `Information` or `Warning` (the rule of the
  `csharp-result-pattern` skill), never `Error`.

## Scopes and exceptions

- `ActivityTrackingOptions` adds `TraceId`, `SpanId` and `ParentId` to every entry as a scope. The default hosts
  (`WebApplication.CreateBuilder`, `Host.CreateApplicationBuilder`) already set it; `AddObservability` sets it explicitly
  for empty and custom hosts.
- `using (logger.BeginScope(new Dictionary<string, object?> { ["OrderId"] = orderId }))` adds fields to every entry in the
  block; keep scopes small (each one is serialized into every entry).
- Pass exceptions as the exception argument (`[LoggerMessage]` method with an `Exception` parameter), never as
  `exception.Message` in the template; log an exception once, where it is handled.

## Log sampling and buffering

.NET 9+ (`Microsoft.Extensions.Telemetry` 10.x, MIT) can sample and buffer log entries. Both act on **every** provider,
the console included:

| API | Effect | Verdict |
|---|---|---|
| `AddTraceBasedSampler()` | Keeps a log entry only if its trace is sampled | Verified: with 50 % trace sampling, half of the console logs disappeared. Avoid it unless losing logs with traces is intended |
| `AddRandomProbabilisticSampler(0.1, LogLevel.Information)` | Keeps 10 % of entries at or below that level | For very high-volume `Information` events, with metrics carrying the counts |
| `AddGlobalBuffer(LogLevel.Information)` | Holds entries at or below the level in memory and writes them only when `GlobalLogBuffer.Flush()` is called (for example on an error) | Entries never flushed are never written; size the buffer and flush on errors |
| `AddPerIncomingRequestBuffer` (`Microsoft.AspNetCore.Diagnostics.Middleware` 10.x) | The same per HTTP request | For "detailed logs only for failed requests" |

Prefer the right levels first; use sampling or buffering only for measured volume problems.

## Redaction

`Microsoft.Extensions.Compliance.Redaction` (redactors) together with `Microsoft.Extensions.Telemetry` (`EnableRedaction`,
and through `Microsoft.Extensions.Telemetry.Abstractions` the logging generator that applies classifications to
`[LoggerMessage]` parameters), all 10.x and MIT, redact classified values:

```csharp
builder.Services.AddRedaction(redaction => redaction.SetRedactor<ErasingRedactor>(new DataClassificationSet(DataTaxonomy.Sensitive)));
builder.Logging.EnableRedaction();

[LoggerMessage(Level = LogLevel.Information, Message = "Customer {CustomerEmail} signed in")]
internal static partial void SignedIn(ILogger logger, [Sensitive] string customerEmail);
```

Define `DataTaxonomy` and the `[Sensitive]` attribute once in the application. Redaction is a safety net; the rule is
still not to log personal data ([security.md](security.md)).

## Volume, CPU and disk

- The console provider writes on a background thread through a queue (`ConsoleLoggerOptions.MaxQueueLength`, 2500 by
  default). `QueueFullMode = Wait` (default) blocks logging threads when stdout cannot keep up; `DropWrite` drops entries
  instead. Keep `Wait` and fix the volume; `DropWrite` only where losing entries is acceptable.
- JSON and the single-line format avoid multi-line entries that log shippers split.
- Rough budget: an `Information` line is 300–800 bytes of JSON. 100 requests/s with 5 entries each is about 2 MB/s, or
  170 GB per day before compression: decide levels with that arithmetic.
- The OpenTelemetry log exporter batches (512 entries, every 5 s by default) with a bounded queue (2048): an unreachable
  collector costs bounded memory, and entries beyond the queue are dropped, not buffered without limit.

## Containers, services and virtual machines

| Environment | Logs |
|---|---|
| Containers (Docker, Kubernetes) | stdout only; the runtime rotates and ships them. Never write files inside the container |
| Linux services (systemd) | stdout; journald stores and rotates them (`journalctl -u service`); set `SystemMaxUse` |
| Windows services | stdout is lost: the default host already adds the Event Log provider on Windows (`Warning` and above); keep it and export OTLP. With a custom host: `if (OperatingSystem.IsWindows()) builder.Logging.AddEventLog();` |
| Files required by policy | A file sink under a permissive license (for example `Serilog.Sinks.File`, Apache-2.0) with size limits, rolling and retention, writing JSON lines |
