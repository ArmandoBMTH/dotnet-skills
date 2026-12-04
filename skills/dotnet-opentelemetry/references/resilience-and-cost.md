# Resilience and cost

## Contents
- [When the collector is missing, down or slow](#when-the-collector-is-missing-down-or-slow)
- [Making export failures visible](#making-export-failures-visible)
- [Shutdown](#shutdown)
- [Memory](#memory)
- [CPU](#cpu)
- [Disk and network](#disk-and-network)

## When the collector is missing, down or slow

Measured on .NET 10 with the kit (52 requests, each writing a warning):

| Collector | Requests | Console logs | Shutdown |
|---|---|---|---|
| Not configured (no `OTEL_EXPORTER_OTLP_ENDPOINT`) | Normal | 52 of 52 | Immediate |
| Refuses connections | Normal (3 ms after export attempts) | 52 of 52 | 0.1 s |
| Unreachable (packets dropped) | Normal | 52 of 52 | 13.6 s (default 10 s timeout); 4.2 s with `OTEL_EXPORTER_OTLP_TIMEOUT=2000` |

Why: exporters run on background threads behind bounded queues; the request path only enqueues. Console logs do not
pass through OpenTelemetry at all.

Rules:

- Add the exporter only where a collector exists (`AddObservability` checks `OTEL_EXPORTER_OTLP_ENDPOINT`);
  `UseOtlpExporter()` without an endpoint exports to `localhost:4317` forever.
- Set `OTEL_EXPORTER_OTLP_TIMEOUT` to 2000–5000 ms.
- Run the collector close to the service (sidecar or node agent): local and quick to answer, it buffers and retries
  toward remote backends with its own persistent queue if needed.
- `OTEL_SDK_DISABLED=true` turns telemetry off without a redeploy; console logs remain.

## Making export failures visible

The SDK reports problems only through its `EventSource` events, which nobody reads by default: a misconfigured endpoint
fails silently. `OpenTelemetryDiagnosticsLogger` (registered by `AddObservability`) listens to the `OpenTelemetry-*`
sources at `Warning` and writes each distinct event at most once per minute, first line only, with the count of
suppressed repetitions (verified: an unreachable collector produced one console warning naming the endpoint). Its
category is excluded from the OpenTelemetry log provider, so the warning does not go to the failing exporter.

For deeper SDK diagnostics, the self-diagnostics file (`OTEL_DIAGNOSTICS.json` in the working directory) writes the SDK's
internal log to disk; use it briefly, not in normal operation.

## Shutdown

The final flush runs when the service provider is disposed, after the hosted services stop, so
`HostOptions.ShutdownTimeout` does not bound it: each signal waits about its export timeout (measured with an unreachable collector: 1.4 to 2.3 times the timeout in
total, 13.6 s at 10 s, 4.2 s at 2 s, 9 s at 4 s). Bound it with `OTEL_EXPORTER_OTLP_TIMEOUT`, and keep the
orchestrator's grace period (Kubernetes `terminationGracePeriodSeconds`, 30 s by default) above the expected total, or
the process is killed and the last batch is lost.

## Memory

| Component | Bound |
|---|---|
| Span and log export queues | 2048 items each, batches of 512 every 5 s (verified defaults); beyond the queue, items are dropped and counted |
| Metrics | Aggregated in place; bounded by the cardinality limit (2000 series per metric) |
| Console logger | `MaxQueueLength` 2500 entries |
| Global log buffer (if used) | Its configured size; entries never flushed are lost |

## CPU

- Disabled log levels cost nothing only with `[LoggerMessage]` (0 bytes, 4 ns per call, verified); templates and
  interpolation allocate even when disabled ([logging.md](logging.md#writing-log-entries-efficiently)).
- A dropped span costs little but is still created (unrecorded) unless nothing listens; tags set on it are kept in
  memory until it ends. Guard expensive tags with `activity is { IsAllDataRequested: true }`, and lower `SampleRatio`
  before removing spans.
- Each log line is formatted once per provider: the console (JSON) and the OpenTelemetry provider both process it. With
  OTLP log export in production, raise the console level to `Warning` if the platform does not need stdout.
- Exclude health checks and scrapes from tracing (`UntracedPaths`).

## Disk and network

- Containers: stdout only; the runtime rotates (`--log-opt max-size`, Kubernetes kubelet rotation).
- Servers: journald limits (`SystemMaxUse`) or a file sink with size-based rolling and retention.
- OTLP over gRPC or HTTP/protobuf is compressed protobuf; the collector batches and compresses again toward backends.
- Volume is controlled by levels first, then sampling: an `Information` entry is a few hundred bytes, multiplied by every
  request.
