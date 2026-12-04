# Workers, consumers and messages

## Contents
- [Workers that survive outages](#workers-that-survive-outages)
- [Consumers: at least once, applied once](#consumers-at-least-once-applied-once)
- [Retries and poison messages](#retries-and-poison-messages)
- [Outbox](#outbox)
- [Broker clients](#broker-clients)
- [Shutdown](#shutdown)

## Workers that survive outages

Since .NET 6 an exception that escapes `BackgroundService.ExecuteAsync` stops the application
(`HostOptions.BackgroundServiceExceptionBehavior = StopHost`, verified default). Restarting does not bring the
database back: the instance crash-loops and its HTTP endpoints go down with it.

```csharp
public sealed class ReportExporter(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<ReportExporter> logger)
    : ResilientBackgroundService(timeProvider, logger)
{
    protected override TimeSpan IdleDelay => TimeSpan.FromSeconds(10);

    protected override async Task<bool> ExecuteOnceAsync(CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();     // a fresh DbContext per iteration
        ExportBatch batch = scope.ServiceProvider.GetRequiredService<ExportBatch>();
        int exported = await batch.RunAsync(stoppingToken);
        return exported > 0;                                                  // true: more may be waiting, no delay
    }
}

builder.Services.AddResilientWorker<ReportExporter>(degradedAfter: TimeSpan.FromMinutes(5));
```

- A failed iteration is logged at `Error` and followed by 0.5–1 s, 1–2 s, 2–4 s … up to `MaxBackoff` (1 min); the
  first success resets it (verified with a fake clock). Override `MinBackoff`, `MaxBackoff` and `IdleDelay`.
- The worker is a singleton: resolve scoped services (a `DbContext`) in a scope per iteration.
- `AddResilientWorker<T>` adds a health check tagged `workers` that turns `Degraded` after failing longer than
  `degradedAfter`. Map it to its own endpoint (`/health/workers`) and alert on it; never put it in liveness or
  readiness.
- The health check sees failing iterations, not a hung one: bound every call inside an iteration with timeouts (the
  dependencies' pipelines) so an iteration always ends.
- Inside an iteration, calls to dependencies still use their own pipelines (timeouts, retries); the worker's backoff is
  the outer, slower loop for persistent outages.
- Several instances running the same worker need coordination: claim rows (`FOR UPDATE SKIP LOCKED`,
  `UPDLOCK, READPAST`) or a lock (`dotnet-redis-patterns`).

## Consumers: at least once, applied once

Brokers, outboxes and retries deliver a message **at least once**. The handler makes the effect happen **once**:

| Technique | How |
|---|---|
| Natural idempotency | The handler sets state (`status = Shipped`) instead of incrementing it |
| Processed-message record | `SaveChangesOnceAsync("order-shipped", message.Id, …)`: the changes and the record commit together; a redelivery returns `false` |
| Idempotency key downstream | Pass the message id as `Idempotency-Key` to HTTP calls the handler makes |
| Version checks | Apply an event only if its version is the next one (optimistic concurrency) |

- The message id comes from the producer (a GUID in the envelope), not from the broker's delivery tag, which changes on
  redelivery.
- Acknowledge after the commit. A crash between commit and acknowledgment causes a redelivery that the record absorbs.

## Retries and poison messages

| Failure | Action |
|---|---|
| Transient (dependency down, timeout) | Retry with backoff: in the handler (a dependency pipeline, short) or by the broker's delayed redelivery (long) |
| Permanent (invalid payload, unknown type, business rule) | No retry: move to a dead-letter queue with the reason |
| Unknown, repeated | After N deliveries (a delivery count from the broker or a counter in the record), dead-letter it |

- Immediate redelivery loops are retry storms: use delayed redelivery or the handler's backoff.
- Keep one retry layer short: handler retries × broker redeliveries multiply ([strategies.md](strategies.md#retry-budgets-across-layers)).
- Validate the envelope and payload before processing (`dotnet-input-validation`); an invalid message is permanent.
- Dead-lettered messages need an owner: an alert, a dashboard and a way to replay them after a fix.

## Outbox

Publishing a message after committing can fail (broker down, crash in between); publishing before committing can
announce something that never happened. The outbox writes the message as a row in the same transaction
(`csharp-design-patterns`, Outbox), and a worker publishes it:

- The dispatcher is a `ResilientBackgroundService`; the broker call goes through a dependency pipeline.
- Mark rows as sent one by one, after each successful publish, so a failure in the middle of a batch does not resend the
  ones already published (the sample's `NotificationDispatcher`).
- Delivery stays at least once: consumers are idempotent.
- Include `traceparent` in the row (`dotnet-opentelemetry`).

## Broker clients

Each client library has its own recovery; know what it does before adding retries around it:

- Connection recovery: most clients reconnect and resubscribe by themselves; register handlers for their connection
  events and log them.
- Publishing: use publisher confirms or acknowledgments; a publish without confirmation can be lost silently. A publish
  that timed out may have succeeded: give messages ids so consumers deduplicate.
- Prefetch or concurrency limits bound how much a slow consumer holds.
- Choose permissively licensed clients (`csharp-design-patterns`, licensing).

## Shutdown

- On stop, the host cancels `stoppingToken` and waits for hosted services up to `HostOptions.ShutdownTimeout` (30 s by
  default); then the process exits. Keep it below the orchestrator's grace period (Kubernetes: 30 s).
- Pass `stoppingToken` to every call so in-flight work ends promptly; an iteration interrupted by shutdown is retried
  after the restart (its effects are idempotent).
- `ResilientBackgroundService` returns as soon as the token is canceled, also while it waits in a backoff (verified).
