# Protecting the service itself

## Contents
- [Answering when a dependency is down](#answering-when-a-dependency-is-down)
- [Request timeouts](#request-timeouts)
- [Load shedding](#load-shedding)
- [Health probes](#health-probes)
- [Graceful shutdown](#graceful-shutdown)

## Answering when a dependency is down

When a required dependency fails after its pipeline gave up, answer **503 Service Unavailable** with `Retry-After` and a
Problem Details body; never a 500 (it reads as a bug) or a request that hangs until the client gives up.

```csharp
builder.Services.AddExceptionHandler<DependencyUnavailableExceptionHandler>();   // the sample's handler, first
builder.Services.AddProblemDetails();             // or AddStandardProblemDetails() of dotnet-problem-details
app.UseExceptionHandler();
```

- Exception handlers run in registration order, and the catch-all `ProblemExceptionHandler` of
  `dotnet-problem-details` handles everything: register the 503 handler before `AddStandardProblemDetails`.

| Exception | `Retry-After` |
|---|---|
| `BrokenCircuitException` | `RetryAfter` of the exception (the rest of the break) |
| `RateLimiterRejectedException` | `RetryAfter` of the exception, if any |
| `TimeoutRejectedException`, `HttpRequestException`, `RetryLimitExceededException` | A few seconds |
| A dependency's own 503 or 429 | The dependency's `Retry-After` |

- The body says that a dependency is unavailable, without naming hosts or including exception messages
  (`dotnet-owasp-security`, `dotnet-problem-details`); the cause goes to the logs with the trace id.
- Verified in the sample: once the inventory circuit opens, the endpoint keeps answering 503 with `Retry-After` and
  `application/problem+json` without calling the dependency.
- Optional dependencies degrade instead: the response omits or defaults the optional part.

## Request timeouts

```csharp
builder.Services.AddRequestTimeouts(options =>
    options.DefaultPolicy = new RequestTimeoutPolicy { Timeout = TimeSpan.FromSeconds(20) });
app.UseRequestTimeouts();
app.MapGet("/api/reports/{id}", GetReport).WithRequestTimeout(TimeSpan.FromMinutes(2));
app.MapGet("/api/orders/stream", StreamOrders).DisableRequestTimeout();   // streams (dotnet-server-sent-events)
```

- The timeout cancels `HttpContext.RequestAborted`: it only stops work that receives that token, so pass the endpoint's
  `CancellationToken` to every call. The default answer is 504.
- Keep it above the total timeouts of the dependencies the endpoint calls in sequence, and below the timeout of the
  caller (gateway, BFF, browser).
- The middleware does not apply while a debugger is attached.

## Load shedding

When this service is saturated, rejecting the excess early with 503 keeps latency acceptable for the rest; queuing
everything makes every request time out.

```csharp
builder.Services.AddRateLimiter(limiter =>
{
    // Per-user abuse limits (429) stay in the security baseline (dotnet-owasp-security).
    limiter.AddConcurrencyLimiter("expensive", options =>
    {
        options.PermitLimit = 32;      // from load tests: what the instance serves within its latency target
        options.QueueLimit = 0;
    });
    limiter.OnRejected = async (context, cancellationToken) =>
    {
        bool shed = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == "expensive";
        if (!shed)
        {
            // Per-client quotas: 429 with Retry-After from the lease (dotnet-problem-details).
            await RateLimiterProblemDetails.OnRejectedAsync(context, cancellationToken);
            return;
        }

        context.HttpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.HttpContext.Response.Headers.RetryAfter = "1";   // concurrency limiters give no retry hint
        await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails = { Status = StatusCodes.Status503ServiceUnavailable, Detail = "The service is busy; try again shortly." },
        });
    };
});

app.UseRateLimiter();
app.MapGet("/api/reports/{id}", GetReport).RequireRateLimiting("expensive");
```

- `RateLimiterProblemDetails` is the helper of `dotnet-problem-details`; the security baseline of `dotnet-owasp-security`
  already calls `UseRateLimiter()` (call it once).
- Apply concurrency limits to the expensive endpoints (reports, exports, searches) so cheap ones keep working.
- 503 tells clients and load balancers that this instance is overloaded; 429 tells one client that it exceeded its quota.
- Kestrel limits (connections, body size, header size) and per-client rate limits are in `dotnet-owasp-security`.
- Autoscaling reacts in minutes; shedding protects the instance until then.

## Health probes

| Probe | Checks | Failing means |
|---|---|---|
| Liveness `/health/live` | Nothing external (`Predicate = _ => false`): the process answers | Restart the container |
| Readiness `/health/ready` | Only this instance's own state: warm-up done, local resources (tag `ready`) | Stop sending traffic to it |
| Startup (orchestrator) | Same as readiness, with a longer threshold | Wait before liveness starts |
| `/health/dependencies` (own endpoint) | Shared dependencies: the database, caches, other services | Dashboards and alerts; no automatic action |
| `/health/workers` (own endpoint) | Workers' state (`Degraded` while failing) | Alert; no automatic action |

```csharp
builder.Services.AddHealthChecks().AddDbContextCheck<OrdersDbContext>(tags: ["dependencies"]);
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.MapHealthChecks("/health/dependencies", new() { Predicate = check => check.Tags.Contains("dependencies") });
```

- Never check other services in liveness: a downstream outage would restart every instance.
- A shared dependency (the database, Valkey, another service) fails for every instance at once: in readiness it would
  take all of them out of the load balancer, so clients get connection errors instead of a 503 with `Retry-After`.
  Keep shared dependencies out of readiness (the `dotnet-server-sent-events` backplane check only holds an instance back
  until its first read at startup, then stays healthy during outages) and
  answer 503 per request (verified in the sample: with the inventory circuit open, requests get 503 while liveness and
  readiness stay healthy).
- Give health checks short timeouts; a check that hangs makes the probe time out.
- With host filtering (`AllowedHosts` set to the real names, `dotnet-owasp-security`), a probe that sends the pod
  address as `Host` gets 400: set `httpHeaders: [{ name: Host, value: api.example.com }]` on the Kubernetes `httpGet`
  probes, or serve the probes on an internal port (`RequireHost("*:8081")`) listed in `AllowedHosts`.
- The orchestrator calls the probes without a token: `/health/live` and `/health/ready` need `AllowAnonymous()` under the
  fallback policy of `dotnet-owasp-security` and `dotnet-auth0`, or every probe gets 401 and no instance becomes ready.
  They reveal nothing (no details in the response outside development). `/health/dependencies` and `/health/workers`
  tell which dependency is down: keep them behind authentication or on an internal port (`RequireHost("*:8081")`).

## Graceful shutdown

1. The orchestrator sends SIGTERM and, in parallel, removes the instance from the load balancer; requests may still
   arrive for a few seconds. A short `preStop` delay (5 s) in Kubernetes covers that window.
2. ASP.NET Core stops accepting connections and waits for requests in flight and hosted services up to
   `HostOptions.ShutdownTimeout` (30 s default; the sample sets 20 s).
3. Then the service provider is disposed and OpenTelemetry flushes its last batch, which `ShutdownTimeout` does not
   bound: about twice `OTEL_EXPORTER_OTLP_TIMEOUT` with an unreachable collector (`dotnet-opentelemetry`).
4. The orchestrator kills the process at the end of its grace period (Kubernetes `terminationGracePeriodSeconds`,
   30 s by default): keep `preStop` + `ShutdownTimeout` + the final export below it (5 s + 20 s + about 4 s with
   `OTEL_EXPORTER_OTLP_TIMEOUT=2000`).

- Long requests and streams receive `RequestAborted`/`ApplicationStopping`; end them cleanly so clients reconnect
  elsewhere.
- Work interrupted by shutdown must be safe to redo (idempotent consumers, outbox rows not yet marked).
