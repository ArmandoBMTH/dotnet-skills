# Trace context

## Contents
- [The identifiers](#the-identifiers)
- [Which identifier to show, log and store](#which-identifier-to-show-log-and-store)
- [Spans of your own](#spans-of-your-own)
- [Sampling](#sampling)
- [Baggage](#baggage)
- [Links](#links)

## The identifiers

W3C Trace Context (a W3C Recommendation) defines the `traceparent` header:

```text
traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01
             │  │                                │                └ flags: 01 = sampled
             │  │                                └ parent span id (16 hex)
             │  └ trace id (32 hex): the same for every span of the request, in every service
             └ version
```

In .NET, `System.Diagnostics.Activity` is the span:

| Property | Value | Use |
|---|---|---|
| `Activity.TraceId` | `0af7651916cd43dd8448eb211c80319c` | **The correlation identifier**: search logs and traces by it |
| `Activity.SpanId` | `751ec8397cd1ce1c` | The operation inside the trace |
| `Activity.Id` | `00-0af76519…-751ec839…-01` | The `traceparent` of this span: what goes to the next hop |
| `Activity.ParentSpanId` | `b7ad6b7169203331` | The caller's span |
| `HttpContext.TraceIdentifier` | `0HNQGTL8A0958:00000001` | Kestrel's connection and request counter; **not** a trace identifier |

ASP.NET Core starts a server activity for every request, continuing an incoming `traceparent` when present (verified:
an incoming trace id is kept in the server span and in every log of the request). `tracestate` carries vendor data and
travels with it.

## Which identifier to show, log and store

| Where | Identifier |
|---|---|
| Every log line | `TraceId` and `SpanId` (scopes from `ActivityTrackingOptions`, added by `AddObservability`) |
| Error responses | `traceId` in Problem Details: ASP.NET Core and the `dotnet-problem-details` kit put `Activity.Id` (the full `traceparent`); its second part is the trace id |
| Success responses that users may quote | The trace id in the body (as the sample does) or `Server-Timing: traceparent;desc="…"` ([propagation-http.md](propagation-http.md#returning-the-trace-to-the-client)) |
| Rows created by a request (audit, outbox) | The `traceparent` (55 characters) or the trace id (32) in a `char` column |
| Messages | `traceparent` and `tracestate` fields ([propagation-data.md](propagation-data.md#messages-queues-and-outbox-rows)) |

Never generate a separate "correlation id" (`X-Correlation-Id: <Guid>`): it duplicates the trace id, is not propagated by
libraries and is invisible to tracing backends. If a legacy client sends one, log it as an attribute and keep the trace
id as the key.

## Spans of your own

```csharp
public static class OrderTelemetry
{
    public const string Name = "Sample.Orders";
    public static readonly ActivitySource Source = new(Name);   // one per component, static
}

using Activity? activity = OrderTelemetry.Source.StartActivity("request shipment");
activity?.SetTag("order.id", orderId);
```

- `StartActivity` returns `null` when nothing listens to the source (and for a child of a dropped span); a span the
  sampler drops is otherwise returned **unrecorded**. Use `?.` always, and guard expensive tags with
  `if (activity is { IsAllDataRequested: true })`.
- `using` ends the span; an activity that is never disposed leaks and keeps `Activity.Current` wrong.
- Name spans by operation (`request shipment`, `process shipment`), not by values; put values in tags.
- Record failures with `activity?.SetStatus(ActivityStatusCode.Error, "description")` and
  `activity?.AddException(exception)` (.NET 9+) where an exception is handled. For unhandled exceptions the ASP.NET Core
  instrumentation sets the span status and `error.type`; the exception details are in the log written by the exception
  handler, correlated by trace id (the instrumentation's `RecordException` option, off by default, would copy stack
  traces into spans).
- Register the source name with `options.ActivitySources.Add(...)`; unregistered sources are not exported.

## Sampling

| Setting | Effect |
|---|---|
| `SampleRatio = 1` (default) | Every trace recorded: development, low traffic |
| `SampleRatio = 0.1` | 10 % of new traces; children follow their parent (`ParentBasedSampler`) |
| `TrustRemoteSampling = false` | An incoming request keeps its trace id, but its server span is sampled at random with the local ratio (`RandomRatioSampler`), ignoring both the flag and the trace id; other spans with a remote parent (message consumers, outbox dispatchers) follow the parent's flag, so the trace stays complete from the request to its consumers |

- Internet-facing services set `TrustRemoteSampling = false`: otherwise any client can force every request to be
  recorded. The ratio sampler alone is not enough there: `TraceIdRatioBasedSampler` decides from the trace id, which the
  client chooses (verified: with ratio 0.01, trace ids starting with `0000000000000001` were recorded 1000 times out of
  1000). Internal services keep it `true`, so one trace is complete across services.
- Keep errors and slow requests with **tail sampling in the collector** (`tail_sampling` processor), not by sampling
  everything in the application.
- Logs are not sampled with traces unless you add a trace-based log sampler; see
  [logging.md](logging.md#log-sampling-and-buffering).

## Baggage

Baggage (`baggage` header, `Activity.AddBaggage`) propagates key-value pairs to every downstream call, including calls to
third parties (verified: baggage added in a request reached the next service's `baggage` header).

- Never put personal data, tokens or authorization decisions in baggage.
- Never trust incoming baggage: it is client input. Do not copy it into logs or decisions without validation.
- By default ASP.NET Core and OpenTelemetry **accept** the `baggage` and `tracestate` of incoming requests and forward them
  to every downstream call (verified). Internet-facing services set `TrustRemoteBaggage = false`: only `traceparent` is
  accepted (`TraceParentOnlyPropagator` in DI, plus the W3C trace context propagator for OpenTelemetry; both are needed,
  verified). Baggage the application adds itself still propagates.
- Disable it for third-party clients ([propagation-http.md](propagation-http.md#third-party-services)).
- Prefer tags on spans and log scopes for local context.

## Links

A span can **link** to other spans instead of having them as parent: use links when one operation processes many
messages (a batch), when a message is processed long after it was produced, or when an internet-facing service starts a
new trace but wants to keep a reference to the client's context. `MessageTraceContext.StartConsumerActivity(...,
continueTrace: false)` creates such a link: the span starts a new trace when no activity is current, and becomes a child
of the current one (a batch span) otherwise, linked to the producer in both cases.
