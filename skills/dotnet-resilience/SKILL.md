---
name: dotnet-resilience
description: Designs, implements and reviews resilience in ASP.NET Core 10 / C# 14 services - outbound HTTP with Microsoft.Extensions.Http.Resilience (attempt and total timeouts, retries with backoff and jitter only for idempotent requests or an Idempotency-Key, Retry-After, circuit breaker, bulkhead, hedging), Polly v8 pipelines for SDKs, brokers and cache commands, SQL Server and PostgreSQL with EF Core execution strategies (what is retried, transactions, verified commits, at-most-once writes), Valkey outages (fail-fast cache, HybridCache fallback), background workers that survive outages, inbound protection (load shedding, request timeouts, health probes, graceful shutdown), retry budgets, telemetry, and fault tests without Docker. Ships verified reusable code, a sample, tests and an audit script. Use whenever a service calls a database, cache, broker or another service, or when reviewing timeouts, retries or failure handling.
when_to_use: Trigger on "resilience", "Polly", "retry", "backoff", "jitter", "circuit breaker", "timeout", "bulkhead", "hedging", "transient fault", "AddStandardResilienceHandler", "Http.Resilience", "ResiliencePipeline", "EnableRetryOnFailure", "execution strategy", "RetryLimitExceededException", "BrokenCircuitException", "TimeoutRejectedException", "Retry-After", "idempotent retry", "Valkey down", "cache outage", "health checks", "readiness", "liveness", "graceful shutdown", "load shedding", "BackgroundService stops", "chaos engineering", "fault injection", "Toxiproxy".
argument-hint: "[Program.cs, an HttpClient or DbContext registration, a worker, or a failure scenario]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: RFC 9110 (idempotent methods, Retry-After), IETF Idempotency-Key HTTP header draft, Polly v8 resilience strategies
---

# Resilience in .NET 10 services

Goal: when a database, cache, broker or another service is **slow, failing or gone**, the service keeps its own promises:
every call ends within a known time, transient failures are absorbed without applying anything twice, persistent
failures are detected and answered fast (503 with `Retry-After`) instead of piling up, optional dependencies degrade
gracefully, and background work resumes by itself when the dependency comes back.

Arguments received: $ARGUMENTS

## Principles

1. **Every remote call has a deadline.** An attempt timeout and a total timeout below the caller's own budget. Nothing
   in the defaults guarantees that: the socket handler connects forever, `HttpClient` waits 100 s, a Valkey backlog
   waits for the command timeout on every call ([references/strategies.md](references/strategies.md#timeouts)).
2. **Retry only what is transient and safe to repeat.** Transient: connection failures, timeouts, 5xx, 408, 429,
   provider-classified database errors. Safe: idempotent methods (RFC 9110), an `Idempotency-Key`, client-chosen
   identifiers, a verified commit. Never retry 4xx, validation, authentication or cancellation
   ([references/http-clients.md](references/http-clients.md#what-is-retried)).
3. **One retry layer, with backoff, jitter, a cap and a budget.** Layers multiply: 3 attempts in the client × 3 in the
   caller × 3 broker redeliveries is 27 calls to a dependency that is already failing.
4. **Fail fast while a dependency is down.** A circuit breaker per dependency, a concurrency limit (bulkhead), a fail-fast
   cache connection; translate the failure into 503 with `Retry-After`, never a 500 or a hanging request.
5. **Degrade instead of cascading.** A cache outage falls back to the database; a shared dependency (database, cache,
   another service) never fails the liveness or readiness probe of the services that use it; they answer 503 instead ([references/inbound-protection.md](references/inbound-protection.md)).
6. **Writes happen at most once.** A lost commit acknowledgment or a redelivered message must not apply an operation
   twice: client-chosen keys, `SaveChangesOnceAsync`, idempotent consumers ([references/databases.md](references/databases.md#unknown-commit-outcome)).
7. **Background work outlives outages.** A failed iteration backs off and retries; it never stops the host
   ([references/messaging-and-workers.md](references/messaging-and-workers.md)).
8. **Configured, validated, observed, tested.** Settings per dependency in configuration, validated at startup; the
   `Polly` meter and logs show retries and open circuits; tests inject the faults ([references/testing.md](references/testing.md)).

## Workflow

- [ ] 1. **Inventory the dependencies**: for each one, how it is called, whether it is required or optional, the latency
      budget of its callers, and which operations are safe to repeat.
- [ ] 2. **Install the kit**: `bash ${CLAUDE_SKILL_DIR}/scripts/install-resilience-kit.sh <project> <namespace>`.
- [ ] 3. **HTTP dependencies**: `services.AddResilientHttpClient<IClient, Client>(configuration.GetSection("Dependencies:X"))`;
      idempotency keys on POST and PATCH that must be retried ([references/http-clients.md](references/http-clients.md)).
- [ ] 4. **Databases**: `EnableRetryOnFailure` with a bounded count and delay, explicit transactions inside
      `CreateExecutionStrategy()`, `SaveChangesOnceAsync` for writes that must not repeat, connection and command
      timeouts in the connection string ([references/databases.md](references/databases.md)).
- [ ] 5. **Valkey**: a fail-fast cache connection, the database as the fallback, locks and idempotency records that fail
      closed ([references/caches-and-valkey.md](references/caches-and-valkey.md)).
- [ ] 6. **Other dependencies** (SDKs, brokers, mail): `AddDependencyResiliencePipeline(name, section, isTransient)` and
      pass the pipeline's token to the call ([references/strategies.md](references/strategies.md)).
- [ ] 7. **Workers and consumers**: derive from `ResilientBackgroundService`, register with `AddResilientWorker<T>()`,
      make handlers idempotent ([references/messaging-and-workers.md](references/messaging-and-workers.md)).
- [ ] 8. **Inbound**: 503 with `Retry-After` for unavailable dependencies, request timeouts, load shedding, liveness and
      readiness probes, shutdown timeouts ([references/inbound-protection.md](references/inbound-protection.md)).
- [ ] 9. **Observe**: the `Polly` meter and logs, alerts on open circuits and on retries per call
      ([references/strategies.md](references/strategies.md#telemetry)).
- [ ] 10. **Test the failures** and run the audit: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-resilience.sh <path>`.

## Example

```csharp
// Program.cs: an HTTP dependency, a database, a non-HTTP dependency and a worker.
builder.Services.AddResilientHttpClient<IInventoryClient, InventoryClient>(
    builder.Configuration.GetSection("Dependencies:Inventory"));

builder.Services.AddDbContext<OrdersDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql
    .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null)
    .CommandTimeout(15)));

builder.Services.AddDependencyResiliencePipeline(
    "notifications", builder.Configuration.GetSection("Dependencies:Notifications"), TransientFailures.IsNetworkFailure);
builder.Services.AddResilientWorker<NotificationDispatcher>();
```

```csharp
// PUT with a client-chosen id: the external call reuses the order id as its idempotency key, the local write is
// verified if the commit acknowledgment is lost, and a repeated request returns the same order.
await inventory.ReserveAsync(new ReservationRequest(id, request.Sku, request.Quantity), cancellationToken);
db.Orders.Add(order);
bool created = await db.SaveChangesOnceAsync("create-order", id.ToString("D"), timeProvider, cancellationToken);
```

```json
"Dependencies": {
  "Inventory": { "BaseAddress": "https://inventory.internal.example/", "AttemptTimeout": "00:00:03", "TotalTimeout": "00:00:10" }
}
```

## Behavior verified on .NET 10

| Situation | Result |
|---|---|
| `AddStandardResilienceHandler()` defaults | Retries **every** method, POST included; 30 s total, 10 s per attempt; the circuit needs 100 calls in 30 s to open |
| Kit client, POST without `Idempotency-Key` failing with 503 | One attempt; with the key, retried with the same key and body |
| `Retry-After: 120` with a 5 s maximum delay | Returned at once to the caller instead of waiting to be cut by the total timeout |
| Dependency keeps failing | The circuit opens; later calls fail at once with `BrokenCircuitException` without reaching it |
| EF Core retry, PostgreSQL refusing connections | Queries, `SaveChanges`, `ExecuteDelete` and `ExecuteUpdate` retried; `ExecuteSqlRaw` and `BeginTransaction` run once |
| EF Core retry, SQL Server refusing connections (10061) or connect timeout (-2) | Not retried unless the number is added to `errorNumbersToAdd` |
| EF Core retry delays | (2ⁿ − 1) s plus up to 10 % randomness, capped by `maxRetryDelay` (measured: 0 ms, then the cap); the defaults (6 retries, 30 s cap) add up to about 56 s of waiting per failing request |
| Commit acknowledgment lost, plain retry | The row is inserted twice; `SaveChangesOnceAsync` verifies the commit and inserts it once |
| Valkey down, `HybridCache` with the default backlog | Every miss waits about the command timeout (6 s with the 5 s default) before the factory runs; with `BacklogPolicy.FailFast`, 0–1 ms |
| Worker iteration throws | Logged, backoff 0.5–1 s, 1–2 s, 2–4 s … up to 1 min; the host keeps running |

## What not to do

- `AddStandardResilienceHandler()` with its defaults on a client that sends POST or PATCH without idempotency keys.
- Stacking resilience handlers, or a retry loop in code around a client that already retries.
- Hand-written `for`/`while` retry loops with `Task.Delay` or `Thread.Sleep`; retries without jitter; `int.MaxValue`
  attempts.
- `new HttpClient()` per call; `HttpClient.Timeout = Timeout.InfiniteTimeSpan` without a pipeline timeout.
- `BeginTransaction` with a retrying strategy outside `CreateExecutionStrategy().ExecuteAsync(...)`; raw SQL that must
  survive failures without an explicit strategy call.
- Store-generated keys for operations that a client or a strategy may repeat.
- Polly v7 APIs (`Policy.Handle`, `WaitAndRetryAsync`) and `Microsoft.Extensions.Http.Polly` in new code.
- Ignoring the cancellation token the pipeline passes to the operation (the timeout then cannot stop it).
- Shared dependencies (database, cache, other services) in the liveness or readiness probe.
- Letting a `BackgroundService` exception escape: since .NET 6 it stops the whole application.

## Related skills

- `dotnet-redis-patterns`: the Valkey connection (its cache connection is fail-fast), idempotency records for incoming
  requests, locks; [references/caches-and-valkey.md](references/caches-and-valkey.md) covers outages.
- `entity-framework-core`: providers, connection strings and migrations; `SaveChangesOnceAsync` needs the
  `ProcessedOperations` table in a migration.
- `dotnet-problem-details`: the 503 body; `Retry-After` on 429 and 503.
- `dotnet-opentelemetry`: the `Polly` meter, logs and traces of retries.
- `csharp-design-patterns`: Outbox, Adapter, Retry and Circuit Breaker in the pattern catalog.
- `csharp-result-pattern`: expected failures as values; a dependency outage stays an exception mapped to 503.
- `dotnet-server-sent-events`: streams are not covered by the HTTP resilience timeouts; reconnection with `Last-Event-ID`.
- `dotnet-owasp-security`: per-client rate limits (429), resource limits, no internal details in errors.
- `dotnet-input-validation`: the `Idempotency-Key` header and message envelopes are input.
- `dotnet-auth0`: token acquisition for machine clients goes through the same resilient `HttpClient` setup.
- `dotnet-testing`: which tests are worth writing; Testcontainers for real database faults.
- `csharp-coding-standards`, `csharp-algorithm-complexity`: conventions; cost of retries and allocations.
- `git-no-ai-attribution`: when committing the kit or changes made with this skill.
- `dotnet-clean-architecture`: the infrastructure building block where this kit installs in a modular monolith.

## References

- [references/strategies.md](references/strategies.md) — timeouts, retries, circuit breakers, bulkheads, hedging, fallback, ordering, budgets, telemetry.
- [references/http-clients.md](references/http-clients.md) — the kit's client, the standard handler, idempotency, `Retry-After`, sockets, hedging, gRPC.
- [references/databases.md](references/databases.md) — EF Core execution strategies for SQL Server and PostgreSQL, transactions, unknown commits, connection settings.
- [references/caches-and-valkey.md](references/caches-and-valkey.md) — Valkey outages, fail-fast cache, `HybridCache` fallback, locks and idempotency records.
- [references/messaging-and-workers.md](references/messaging-and-workers.md) — workers, consumers, poison messages, outbox, shutdown.
- [references/inbound-protection.md](references/inbound-protection.md) — 503 and `Retry-After`, load shedding, request timeouts, health probes, graceful shutdown.
- [references/testing.md](references/testing.md) — stub handlers, unresponsive sockets, commit faults, chaos strategies, Toxiproxy.
- [references/libraries.md](references/libraries.md) — packages, versions and licenses.
- [references/sources.md](references/sources.md) — sources and the behavior verified by running code.

## Scripts and assets

| Path | Purpose |
|---|---|
| `scripts/install-resilience-kit.sh <dest> <ns> [--tests] [--force]` | Copies the kit with your namespace; with `--tests`, only its tests that need no sample |
| `scripts/audit-resilience.sh <path> [--strict]` | Finds retried unsafe requests, stacked handlers, hand-written retry loops, transactions outside the execution strategy, Polly v7, missing jitter, dependency checks in liveness and other risks (rules RSL001–RSL012); exit code 1 only with `--strict` |
| `assets/code` | `AddResilientHttpClient` and `IdempotentRequests`, `AddDependencyResiliencePipeline` and `TransientFailures`, `ResilientBackgroundService` with `AddResilientWorker`, `SaveChangesOnceAsync` with `ProcessedOperation` |
| `assets/sample` | An order API: idempotent `PUT` over a flaky inventory service, PostgreSQL or SQL Server with retries, a notification outbox worker, 503 with `Retry-After`, health probes |
| `assets/tests` | xUnit v3 tests (67) of the client pipeline, pipelines, workers, verified commits, real database drivers against refused and silent sockets, cache outages without Docker, and the sample's API on PostgreSQL in Testcontainers (Docker) |
