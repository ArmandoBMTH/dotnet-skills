# Metrics

## Contents
- [Built-in meters](#built-in-meters)
- [Meters of your own](#meters-of-your-own)
- [Cardinality](#cardinality)
- [Metrics, logs or spans](#metrics-logs-or-spans)

## Built-in meters

Meters published by an ASP.NET Core 10 application (verified with a `MeterListener`):

| Meter | Examples |
|---|---|
| `Microsoft.AspNetCore.Hosting` | `http.server.request.duration`, `http.server.active_requests` |
| `Microsoft.AspNetCore.Server.Kestrel` | `kestrel.active_connections`, `kestrel.connection.duration`, queued connections |
| `Microsoft.AspNetCore.Routing` | Route match attempts |
| `Microsoft.AspNetCore.MemoryPool` | Pooled memory of the server |
| `System.Net.Http` | `http.client.request.duration`, open connections |
| `System.Runtime` | GC, heap size, allocations, thread pool, exceptions, CPU time |

`System.Runtime` is built into .NET 9 and later: `AddMeter("System.Runtime")` replaces the
`OpenTelemetry.Instrumentation.Runtime` package. `AddObservability` adds these meters (the ASP.NET Core and
`HttpClient` instrumentation methods enable the corresponding built-in meters).

Resilience pipelines (Polly, `Microsoft.Extensions.Http.Resilience`) publish the `Polly` meter
(`resilience.polly.strategy.events`, attempt and pipeline durations): add it with `options.Meters.Add("Polly")` to
alert on open circuits and retry ratios (`dotnet-resilience`).

## Meters of your own

```csharp
public static class OrderTelemetry
{
    public const string Name = "Sample.Orders";
    private static readonly Meter s_meter = new(Name);

    public static readonly Counter<long> ShipmentsRequested = s_meter.CreateCounter<long>(
        "orders.shipments.requested", unit: "{shipment}", description: "Shipments requested.");
}

OrderTelemetry.ShipmentsRequested.Add(1, new KeyValuePair<string, object?>("outcome", "accepted"));
```

- One static `Meter` per component, its name registered with `options.Meters.Add(...)`; instruments created once. Meters
  of other kits are registered the same way, for example `options.Meters.Add(SseMetrics.MeterName)` for the server-sent
  event streams (`dotnet-server-sent-events`).
- Names follow the semantic conventions style: lowercase, dot-separated namespaces (`orders.shipments.requested`), units
  in UCUM (`s`, `By`, `{shipment}`), durations in seconds with a histogram.
- `Counter` for things that only increase, `UpDownCounter` for current amounts, `Histogram` for durations and sizes,
  observable instruments to read a value on collection (as `SseMetrics` of the `dotnet-server-sent-events` skill does).
- In libraries and services with dependency injection, `IMeterFactory` creates meters scoped to the service provider
  (better isolation in tests); static meters are fine in applications.

## Cardinality

Each distinct combination of tag values is a separate time series kept in memory until export. The OpenTelemetry .NET
SDK caps each metric at 2000 combinations by default and folds the rest into an overflow series.

- Tags: closed sets (`outcome`, `http.request.method`, `http.route`, a status class), never identifiers (order, user,
  tenant ids, URLs with ids, email addresses).
- Per-identifier questions ("how many shipments for this order?") belong in logs and spans.

## Metrics, logs or spans

| Question | Signal |
|---|---|
| How many, how fast, how full, over time | Metric |
| What happened to this request, across services | Trace |
| What exactly happened at this step, with its values | Log, correlated by `TraceId` |
| Alert | Metric (cheap, aggregated); link the alert to example traces |
