# Resilience strategies

## Contents
- [Which strategy for which failure](#which-strategy-for-which-failure)
- [Timeouts](#timeouts)
- [Retries](#retries)
- [Circuit breakers](#circuit-breakers)
- [Bulkheads and rate limiters](#bulkheads-and-rate-limiters)
- [Hedging and fallback](#hedging-and-fallback)
- [Order of strategies](#order-of-strategies)
- [Retry budgets across layers](#retry-budgets-across-layers)
- [Pipelines for non-HTTP dependencies](#pipelines-for-non-http-dependencies)
- [Telemetry](#telemetry)

## Which strategy for which failure

| Failure | Strategy | Effect |
|---|---|---|
| Slow or hung dependency | Attempt timeout + total timeout | The call ends at a known time; threads and connections are released |
| Brief failure (dropped connection, failover, 503 during a deployment) | Retry with exponential backoff and jitter | Absorbed without the caller noticing |
| Dependency down for seconds or minutes | Circuit breaker | Calls fail at once instead of waiting; the dependency is not flooded while recovering |
| Dependency slow under load, too many calls in flight | Bulkhead (concurrency limiter) | One slow dependency cannot use every thread, socket or connection of the process |
| Tail latency of a read with several replicas | Hedging | A second request after a delay; the first answer wins |
| Optional data unavailable | Fallback | A cached, default or partial result instead of an error |
| Overload of this service | Load shedding (inbound) | 503 with `Retry-After` early, instead of timeouts for everybody ([inbound-protection.md](inbound-protection.md)) |

Polly v8 (`Polly.Core`, BSD-3-Clause) implements them as strategies composed in a `ResiliencePipeline`;
`Microsoft.Extensions.Http.Resilience` (MIT) applies a pipeline to `HttpClient`, and `Microsoft.Extensions.Resilience`
adds dependency injection and telemetry enrichment.

## Timeouts

Defaults that wait too long (verified on .NET 10):

| Component | Default | Set it to |
|---|---|---|
| `SocketsHttpHandler.ConnectTimeout` | Infinite | 2–5 s (kit: `ConnectTimeout`) |
| `HttpClient.Timeout` | 100 s | Above the pipeline's total timeout, as a backstop (kit: total + 1 s) |
| Standard resilience handler | 10 s per attempt, 30 s total | From the caller's budget (kit default: 5 s and 15 s) |
| Npgsql `Timeout` / `Command Timeout` | 15 s / 30 s | 5 s / 15–30 s for request paths |
| SqlClient `Connect Timeout` / `CommandTimeout` | 15 s / 30 s | 5 s / 15–30 s for request paths |
| StackExchange.Redis `connectTimeout` / `asyncTimeout` | 5 s / 5 s | 1–2 s / 1–2 s for a cache next to the service |
| `HostOptions.ShutdownTimeout` | 30 s | Below the orchestrator's grace period |

Rules:

- Derive timeouts from the latency budget of the caller: a request with a 10-second budget cannot afford a 30-second
  total timeout on one of its dependencies. Each layer's total is shorter than the layer above.
- The attempt timeout is longer than the dependency's normal p99, so healthy but slow calls are not retried.
- A timeout cancels through the `CancellationToken` the pipeline passes to the operation; an operation that ignores it
  keeps running (Polly anti-pattern). `TimeoutRejectedException`, not `TimeoutException`, is thrown.
- A timeout does not undo work: the dependency may still complete the request. Treat a timed-out write as "outcome
  unknown" (idempotency keys, verification).

## Retries

| Setting | Recommended | Why |
|---|---|---|
| What is handled | Transient failures only (see [http-clients.md](http-clients.md#what-is-retried), `TransientFailures`) | Permanent failures fail the same way every time |
| Which operations | Safe to repeat: reads, idempotent writes, writes with a key | A failed attempt may have been applied |
| Attempts | 2–3 retries | Each one adds load to a dependency that is already failing |
| Backoff | Exponential with jitter, a base of 0.1–1 s, a cap (`MaxDelay`) | Instances that failed together must not retry together |
| Server hints | Honor `Retry-After`, up to the cap | Waiting longer than the budget allows is useless |

Polly's retry defaults (3 retries, 2-second constant delay, no jitter) are not those of the HTTP standard handler
(3 retries, 2-second exponential base with jitter). With exponential backoff, Polly's jitter uses the decorrelated
jitter V2 formula; with constant or linear backoff, it adds ±25 %.

- Never retry an `OperationCanceledException` caused by the caller.
- Do not branch retry behavior on the request URL or use retries for periodic work (Polly anti-patterns): use separate
  pipelines and a timer.

## Circuit breakers

States: **closed** (calls pass, failures are sampled), **open** (calls fail at once with `BrokenCircuitException`
during the break duration), **half-open** (one probe call decides).

| Setting | Polly / standard handler | Kit | Notes |
|---|---|---|---|
| `FailureRatio` | 0.1 | 0.5 | Fraction of failed calls in the window |
| `MinimumThroughput` | 100 | 20 | Below this number of calls in the window the circuit never opens: with 100, a dependency called 50 times per 30 s never trips |
| `SamplingDuration` | 30 s | 30 s | The standard handler requires at least twice the attempt timeout |
| `BreakDuration` | 5 s | 5 s | Or `BreakDurationGenerator` for a growing break |

- One circuit per dependency, and per authority when one client calls several hosts (`SelectPipelineByAuthority()`).
- The circuit is **per process**: ten instances each discover the outage on their own, which is acceptable; do not share
  circuit state through a cache that may itself be down.
- Count failures that indicate the dependency is unhealthy (5xx, timeouts, connection errors), not 4xx caused by the
  caller.
- `BrokenCircuitException.RetryAfter` gives the remaining break: use it for the 503 `Retry-After`.
- `CircuitBreakerManualControl` isolates a dependency on purpose (maintenance); `CircuitBreakerStateProvider` exposes the
  state for diagnostics. Do not check the state before calling instead of handling the exception (Polly anti-pattern).

## Bulkheads and rate limiters

- A **concurrency limiter** with a queue of 0 bounds the calls in flight to one dependency; the excess fails at once
  with `RateLimiterRejectedException`. The standard handler includes one (1,000 permits by default; kit: 100, set
  `MaxConcurrentRequests` from what the dependency can serve).
- A **rate limiter** (`Polly.RateLimiting`, `System.Threading.RateLimiting`) enforces a quota of a third party (requests
  per second); prefer the dependency's own `429` + `Retry-After` when it has one.
- Rate limiters are disposable: when created outside the pipeline, dispose them; pipelines from dependency injection
  dispose theirs.

## Hedging and fallback

- **Hedging** sends another attempt after a delay (or immediately after a failure) and takes the first success. Use it
  for idempotent reads with several replicas and a strict latency target. It multiplies load: limit the hedged
  attempts, and never hedge writes without idempotency keys. `AddStandardHedgingHandler()` uses one circuit breaker per
  endpoint so unhealthy replicas are skipped.
- **Fallback** returns a substitute (cached value, default, partial result) for optional data. Do not use it to replace
  exceptions with other exceptions, or as a retry (Polly anti-patterns); keep the fallback cheap and independent of
  the failing dependency.

## Order of strategies

From the outside in, as the standard handler does:

```text
concurrency limit → total timeout → retry → circuit breaker → attempt timeout → call
```

- The total timeout encloses retries and their delays; the attempt timeout is inside the retry, so a slow attempt is
  cut and retried.
- The circuit breaker inside the retry sees every attempt; when it opens, the retry receives
  `BrokenCircuitException`, which is not retried.
- A fallback, when used, goes outermost so it also covers timeouts and open circuits.

## Retry budgets across layers

```text
Browser → BFF (3 attempts) → API (3 attempts) → database (EF: 1 + 6 retries)
1 user action against a failing database = 3 × 3 × 7 = 63 database attempts
```

- Retry in **one** layer, normally the one closest to the failing dependency; outer layers use timeouts and circuit
  breakers, and pass failures on as 503 with `Retry-After`.
- Message redelivery is a retry layer too: with broker redeliveries, keep handler retries low.
- Lower EF Core's defaults on request paths (`maxRetryCount: 3`, `maxRetryDelay: 5 s`): six retries with a 30-second cap
  wait about 56 s ([databases.md](databases.md#execution-strategies)).
- Alert on the ratio of retries to calls (`resilience.polly.strategy.events` with `event.name = OnRetry`).

## Pipelines for non-HTTP dependencies

`AddDependencyResiliencePipeline` registers total timeout → retry → circuit breaker → attempt timeout from a
configuration section:

```csharp
builder.Services.AddDependencyResiliencePipeline(
    "mail",
    builder.Configuration.GetSection("Dependencies:Mail"),
    exception => TransientFailures.IsNetworkFailure(exception) || exception is SmtpTransientException);

public sealed class MailSender([FromKeyedServices("mail")] ResiliencePipeline pipeline, IMailClient client)
{
    public async Task SendAsync(MailMessage message, CancellationToken cancellationToken) =>
        await pipeline.ExecuteAsync(
            static async (state, token) => await state.client.SendAsync(state.message, token), // the pipeline's token
            (client, message),
            cancellationToken);
}
```

- Build a pipeline once (dependency injection or a static field) and reuse it: circuit breaker state lives in the
  pipeline instance. `new ResiliencePipelineBuilder()` per call resets the circuit every time.
- The state overload (`static` lambda + state tuple) avoids a closure allocation per call.
- `TransientFailures.IsNetworkFailure` covers sockets, timeouts, HTTP status codes and `DbException.IsTransient`
  (implemented by Npgsql; SqlClient leaves it `false`). Add the client library's own exceptions.
- Retry only idempotent operations: sending a mail twice is a duplicate unless the provider deduplicates by an
  identifier you send.

## Telemetry

`AddResiliencePipeline` and the HTTP handlers enable Polly telemetry:

| Signal | Name | Use |
|---|---|---|
| Counter | `resilience.polly.strategy.events` (`event.name`: `OnRetry`, `OnTimeout`, `OnCircuitOpened`, `OnCircuitHalfOpened`, `OnCircuitClosed`, `OnRateLimiterRejected`, `OnHedging`, `OnFallback`) | Alerts: circuit opened, retry ratio |
| Histogram | `resilience.polly.strategy.attempt.duration` | Latency per attempt, attempt number, handled or not |
| Histogram | `resilience.polly.pipeline.duration` | Latency of the whole call, retries included |
| Logs | Category `Polly`: retries at `Warning`, circuit opened at `Error` | Correlated by trace id |

- Register the `Polly` meter with OpenTelemetry (`options.Meters.Add("Polly")` with the `dotnet-opentelemetry` kit, or
  `metrics.AddMeter("Polly")`).
- Tags: `pipeline.name`, `strategy.name`, `operation.key`; keep them low-cardinality (no URLs with identifiers).
- Logs of every retry at `Warning` can be loud during an outage: set the `Polly` category to `Warning` and alert on the
  metrics instead of reading logs.
- `Microsoft.Extensions.Resilience` adds the `error.type`, `request.name` and `request.dependency.name` tags to the
  Polly metrics.
