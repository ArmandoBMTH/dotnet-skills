# Outbound HTTP

## Contents
- [The kit's client](#the-kits-client)
- [What is retried](#what-is-retried)
- [Idempotency keys](#idempotency-keys)
- [Retry-After](#retry-after)
- [Sockets and connection lifetime](#sockets-and-connection-lifetime)
- [The standard handler without the kit](#the-standard-handler-without-the-kit)
- [Several hosts, hedging and dynamic settings](#several-hosts-hedging-and-dynamic-settings)
- [Streams, gRPC and static clients](#streams-grpc-and-static-clients)
- [Mapping failures to responses](#mapping-failures-to-responses)

## The kit's client

```csharp
builder.Services.AddResilientHttpClient<IInventoryClient, InventoryClient>(
    builder.Configuration.GetSection("Dependencies:Inventory"));
```

```json
"Dependencies": {
  "Inventory": {
    "BaseAddress": "https://inventory.internal.example/",
    "AttemptTimeout": "00:00:03",
    "TotalTimeout": "00:00:10",
    "MaxRetryAttempts": 2,
    "MaxConcurrentRequests": 50
  }
}
```

| Option | Default | Standard handler default |
|---|---|---|
| `AttemptTimeout` / `TotalTimeout` | 5 s / 15 s | 10 s / 30 s |
| `MaxRetryAttempts`, `RetryBaseDelay`, `RetryMaxDelay` | 2, 500 ms, 5 s (exponential, jitter) | 3, 2 s, none |
| `CircuitBreakerFailureRatio`, `MinimumThroughput`, `SamplingDuration`, `BreakDuration` | 0.5, 20, 30 s, 5 s | 0.1, 100, 30 s, 5 s |
| `MaxConcurrentRequests` | 100 | 1,000 |
| `ConnectTimeout`, `PooledConnectionLifetime` | 3 s, 5 min | Infinite, infinite |
| Methods retried | Idempotent ones, or with `Idempotency-Key` | All, POST included |

- Options are named after the client interface and validated at startup (`ValidateOnStart`): an attempt timeout not
  shorter than the total, a sampling window shorter than two attempt timeouts (the handler rejects it at the first
  request), a connect timeout above the attempt timeout, or more than 10 retries stop the application with a clear
  message.
- `MaxRetryAttempts: 0` disables retries (Polly itself requires at least one; the kit declines them in the predicate).
- Authentication and other handlers added to the returned builder run **outside** the pipeline: they run once per
  call, and a token handler refreshing on 401 is not retried by the pipeline.

## What is retried

| Outcome | Retried | Counted by the circuit breaker |
|---|---|---|
| 5xx, 408, 429 | Yes, for idempotent requests | Yes |
| `HttpRequestException` (connection refused, reset, DNS) | Yes, for idempotent requests | Yes |
| Attempt timeout (`TimeoutRejectedException`) | Yes, for idempotent requests | Yes |
| 4xx other than 408 and 429 (verified: 400, 401, 404, 409) | No | No |
| Caller cancellation | No | No |
| Open circuit, concurrency limit reached | No (`BrokenCircuitException`, `RateLimiterRejectedException`) | — |

Idempotent requests are those of `IdempotentRequests.CanRetry`: GET, HEAD, OPTIONS, TRACE, PUT and DELETE (idempotent
by RFC 9110), and POST or PATCH with an `Idempotency-Key` header.

- PUT and DELETE are idempotent only if the server implements them so: a retried DELETE may answer 404 after the first
  attempt deleted the resource; treat that as success. Conditional requests (`If-Match`) answer 412 on a retry that
  already applied.
- The body is sent again on each attempt: `JsonContent`, `StringContent` and `ByteArrayContent` can be (verified: same
  body and key on the retry); a `StreamContent` over a non-seekable stream cannot. Buffer it or do not retry.

## Idempotency keys

```csharp
using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "api/reservations")
{
    Content = JsonContent.Create(reservation),
}.WithIdempotencyKey(reservation.OrderId.ToString("D"));
using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);
```

- The key identifies the **operation**, not the attempt: derive it from the order, payment or message identifier, so
  a redelivered message or a client retry reuses it.
- It only helps if the server stores keys and returns the first result for a repeated key (draft IETF "The
  Idempotency-Key HTTP Header Field"; the server side is in `dotnet-redis-patterns`). Check the provider's documentation:
  payment and messaging APIs usually support it, with a retention period.
- Without server support, do not add the header to make a POST retryable; leave it unretried and reconcile.

## Retry-After

- The standard handler honors `Retry-After` (seconds or a date) on 429 and 503 (`ShouldRetryAfterHeader` is `true`).
- The kit does not retry when the requested wait exceeds `RetryMaxDelay`: it returns the response, so the caller can
  pass the wait on (verified: `Retry-After: 120` returned at once with the header; `Retry-After: 1` waited 1 s).
- Forward a dependency's wait in your own 503 so your clients back off too ([inbound-protection.md](inbound-protection.md)).

## Sockets and connection lifetime

- `IHttpClientFactory` pools handlers; never `new HttpClient()` per call (socket exhaustion) nor one static client
  without `PooledConnectionLifetime` (DNS changes are never seen).
- `PooledConnectionLifetime` (kit: 5 min) recycles connections so a failover or a blue-green switch is followed.
- `ConnectTimeout` (kit: 3 s): the default is infinite, bounded only by the attempt timeout.
- `MaxConnectionsPerServer` is unlimited by default; the concurrency limiter bounds requests instead.
- HTTP/2 multiplexes requests over one connection; a stalled connection affects every request on it, so keep attempt
  timeouts even with HTTP/2.

## The standard handler without the kit

```csharp
builder.Services.AddHttpClient<CatalogClient>(client => client.BaseAddress = new Uri("https://catalog.internal.example/"))
    .AddStandardResilienceHandler(options =>
    {
        options.Retry.DisableForUnsafeHttpMethods();        // POST, PATCH, PUT, DELETE, CONNECT are not retried
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(3);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10); // at least twice the attempt timeout
        options.CircuitBreaker.MinimumThroughput = 20;
    });
```

- `DisableForUnsafeHttpMethods()` disables PUT and DELETE too; `DisableFor(HttpMethod.Post, HttpMethod.Patch)` keeps them.
- Only one resilience handler per client. `ConfigureHttpClientDefaults(b => b.AddStandardResilienceHandler())` applies
  one to every client; a client that needs another pipeline calls `RemoveAllResilienceHandlers()` first (an
  experimental API in 10.11.1: the build fails with `EXTEXP0001` until you suppress it where it is called).
- Custom pipelines: `AddResilienceHandler("name", builder => ...)` with `HttpRetryStrategyOptions`,
  `HttpCircuitBreakerStrategyOptions` and `AddTimeout`. A custom retry `ShouldHandle` must still handle
  `TimeoutRejectedException` if attempt timeouts should be retried.

## Several hosts, hedging and dynamic settings

- One client calling several hosts (a partner per tenant, a URL from configuration): `SelectPipelineByAuthority()` gives
  each scheme + host + port its own circuit breaker and limiter, so one failing host does not open the circuit for the
  others.
- `AddStandardHedgingHandler()` for idempotent reads against replicas (`ConfigureOrderedGroups` /
  `ConfigureWeightedGroups` for endpoints); defaults (printed on 10.11.1): 30 s total, one hedged attempt after 2 s
  (`Hedging.MaxHedgedAttempts`, up to 10), per-endpoint circuit breakers.
- Dynamic reload: `AddResilienceHandler(name, (builder, context) => { context.EnableReloads<HttpRetryStrategyOptions>("RetryOptions"); ... })`
  rebuilds the pipeline when the named options change. The kit reads its options when the pipeline is first built;
  restart to apply changes.

## Streams, gRPC and static clients

- Server-sent events and other streams (`HttpCompletionOption.ResponseHeadersRead`): the pipeline's timeouts end when
  the headers arrive and do not interrupt the body; reconnection is the stream client's job (`dotnet-server-sent-events`).
- gRPC: `services.AddGrpcClient<T>().AddStandardResilienceHandler()` needs `Grpc.Net.ClientFactory` 2.64.0 or later;
  gRPC's own retry policy (service config) is an alternative, not an addition.
- Without dependency injection: build a `ResiliencePipeline<HttpResponseMessage>` and wrap a `SocketsHttpHandler` with
  `ResilienceHandler` (`new HttpClient(new ResilienceHandler(pipeline) { InnerHandler = socketsHandler })`).

## Mapping failures to responses

The exceptions that reach the caller after the pipeline gave up:

| Exception or result | Meaning | Answer of this service |
|---|---|---|
| `BrokenCircuitException` | The dependency is considered down (`RetryAfter` = remaining break) | 503 + `Retry-After` |
| `TimeoutRejectedException` | The total timeout elapsed | 503 (or 504 for a gateway) + `Retry-After` |
| `RateLimiterRejectedException` | Too many calls in flight from this process | 503 + `Retry-After` |
| `HttpRequestException` | Connection failure after the retries | 503 + `Retry-After` |
| Response 5xx, 408, 429 after the retries | The dependency answered with a failure | 503 + its `Retry-After` |
| Response 4xx | A contract or input problem | A bug or a mapped business error, never a retry |

The sample's `DependencyUnavailableExceptionHandler` writes these as Problem Details with `Retry-After`
(`dotnet-problem-details`), and logs the cause without exposing it.
