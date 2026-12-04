# Testing resilience

## Contents
- [What is worth testing](#what-is-worth-testing)
- [HTTP dependencies: a stub at the bottom of the pipeline](#http-dependencies-a-stub-at-the-bottom-of-the-pipeline)
- [Time](#time)
- [Real drivers against failing sockets](#real-drivers-against-failing-sockets)
- [Unknown commit outcome](#unknown-commit-outcome)
- [Network faults with Toxiproxy](#network-faults-with-toxiproxy)
- [Chaos strategies](#chaos-strategies)
- [The kit's tests](#the-kits-tests)

## What is worth testing

Test the decisions **your** code makes, against the real pipeline: which requests are retried, what a caller receives
when a dependency is down, that a write is applied once, that a worker keeps running. Do not test that Polly retries
(it does); test that *your configuration* retries what it should and nothing else (`dotnet-testing`).

| Worth a test | Not worth a test |
|---|---|
| POST without a key is not retried; with a key, the key is reused | That `AddRetry` retries three times |
| Invalid resilience settings stop startup | Every option's default value |
| A dependency outage gives 503 with `Retry-After` | Exact jittered delays |
| A redelivered message changes nothing | Logging of every retry |

## HTTP dependencies: a stub at the bottom of the pipeline

Replace only the primary handler, so the resilience pipeline runs for real:

```csharp
StubHttpHandler inventory = StubHttpHandler.Sequence(503, 503, 200);
services.AddResilientHttpClient<IInventoryClient, InventoryClient>(configuration)
    .ConfigurePrimaryHttpMessageHandler(() => inventory);      // in WebApplicationFactory: services.AddHttpClient(nameof(IInventoryClient)).ConfigurePrimaryHttpMessageHandler(...)

// ... call ...
Assert.Equal(3, inventory.Received.Count);
Assert.All(inventory.Received, request => Assert.Equal("order-42", request.IdempotencyKey));
```

- `StubHttpHandler` (in `assets/tests`) records method, path, `Idempotency-Key`, body and arrival time of each attempt.
- Use short timeouts and delays in tests (milliseconds) through configuration, not a different pipeline.
- A handler that waits on the cancellation token simulates a hung dependency; the attempt timeout must cut it.

## Time

- Workers and anything that takes `TimeProvider` run with `FakeTimeProvider`
  (`Microsoft.Extensions.TimeProvider.Testing` 10.x): advance the clock in small steps and let continuations run between
  steps (`ResilientBackgroundServiceTests`). Advance only while the worker waits on a timer (count the timers a wrapping
  `TimeProvider` creates and fires): advancing blindly races the worker's continuation and inflates measured delays.
- Polly pipelines from dependency injection use the real clock unless a `TimeProvider` is registered; keep their delays
  short in tests rather than faking time for the whole host (a fake clock that nobody advances blocks every retry).

## Real drivers against failing sockets

Many failures need no container: a port where nothing listens (connection refused) and a server that accepts and never
answers (a hung server or a dropped path). `UnresponsiveServer` provides both:

```csharp
await using UnresponsiveServer server = new();
await using ProbeContext context = PostgreSql($"Host=127.0.0.1;Port={server.Port};...;Timeout=1;Pooling=false");
await Assert.ThrowsAsync<RetryLimitExceededException>(() => context.Items.ToListAsync(cancellationToken));
```

This is how the skill verified what EF Core retries for PostgreSQL and SQL Server, and how `HybridCache` behaves with
Valkey down (`DatabaseOutageTests`, `CacheOutageTests`).

## Unknown commit outcome

A `DbTransactionInterceptor` that throws in `TransactionCommittedAsync` simulates a connection lost after the commit
reached the database; a small `ExecutionStrategy` subclass retries that exception like a provider would:

```csharp
private sealed class RetryOnLostConnection(ExecutionStrategyDependencies dependencies)
    : ExecutionStrategy(dependencies, maxRetryCount: 3, maxRetryDelay: TimeSpan.FromMilliseconds(10))
{
    protected override bool ShouldRetryOn(Exception exception) => exception is ConnectionLostException;
}

options.UseSqlite(connectionString, sqlite => sqlite.ExecutionStrategy(dependencies => new RetryOnLostConnection(dependencies)))
    .AddInterceptors(new LoseCommitAcknowledgment());
```

SQLite is acceptable here because the test exercises EF Core's client-side logic (the strategy, the interceptor, the
verification query), not the engine (`dotnet-testing` keeps SQLite out of data-behavior tests). The sample's endpoints
depend on keys and constraints, so `OrdersApiTests` runs them on PostgreSQL in Testcontainers (`OrdersDatabaseServer`,
one database per factory).

SQLite runs in memory with a shared cache (`Mode=Memory;Cache=Shared`, one connection kept open) so a second
connection can play a concurrent delivery. Use one connection per context: a single `SqliteConnection` shared by a
worker and requests fails under concurrency.

## Network faults with Toxiproxy

For latency, bandwidth limits or connections cut in the middle of a session against the real server, put Toxiproxy (MIT)
between the client and the container (Docker required):

```csharp
INetwork network = new NetworkBuilder().Build();
PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18.7-alpine").WithNetwork(network).WithNetworkAliases("postgres").Build();
ToxiproxyContainer toxiproxy = new ToxiproxyBuilder("ghcr.io/shopify/toxiproxy:2.12.0").WithNetwork(network).Build();
await Task.WhenAll(postgres.StartAsync(cancellationToken), toxiproxy.StartAsync(cancellationToken));

using HttpClient admin = new()
{
    BaseAddress = new Uri($"http://{toxiproxy.Hostname}:{toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.ToxiproxyControlPort)}/"),
};
await admin.PostAsJsonAsync("proxies", new { name = "postgres", listen = $"0.0.0.0:{ToxiproxyBuilder.FirstProxiedPort}", upstream = "postgres:5432" }, cancellationToken);
string connectionString =
    $"Host={toxiproxy.Hostname};Port={toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.FirstProxiedPort)};Database=postgres;Username=postgres;Password=postgres";

// Faults: 2 s of latency on every response, or the proxy switched off (connections refused and cut).
await admin.PostAsJsonAsync("proxies/postgres/toxics", new { type = "latency", attributes = new { latency = 2000 } }, cancellationToken);
await admin.PostAsJsonAsync("proxies/postgres", new { enabled = false }, cancellationToken);
```

The same works for Valkey (`upstream = "valkey:6379"`) and any TCP dependency. Keep such tests few: they are slow and
cover the drivers' behavior more than your code.

## Chaos strategies

Polly's chaos strategies inject faults, outcomes and latency in a running environment (staging, or production at low
rates) to check that alerts, circuits and fallbacks work:

```csharp
builder.Services.AddResilientHttpClient<IInventoryClient, InventoryClient>(builder.Configuration.GetSection("Dependencies:Inventory"))
    .AddResilienceHandler("chaos", (pipeline, context) =>
    {
        IHostEnvironment environment = context.ServiceProvider.GetRequiredService<IHostEnvironment>();
        bool enabled = environment.IsStaging();
        pipeline
            .AddChaosLatency(new ChaosLatencyStrategyOptions { Enabled = enabled, InjectionRate = 0.05, Latency = TimeSpan.FromSeconds(4) })
            .AddChaosOutcome(new ChaosOutcomeStrategyOptions<HttpResponseMessage>
            {
                Enabled = enabled,
                InjectionRate = 0.05,
                OutcomeGenerator = static _ => ValueTask.FromResult<Outcome<HttpResponseMessage>?>(
                    Outcome.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))),
            });
    });
```

- Chaos strategies are enabled by default once added; gate them with `Enabled`/`EnabledGenerator` (environment, a
  feature flag, a header from a test client).
- The chaos handler is added after the standard one, so it sits inside it and its faults go through the retries and
  the circuit breaker as real ones would.
- Their telemetry events (`Chaos.OnLatency`, `Chaos.OnOutcome`) appear in the `Polly` meter.

## The kit's tests

`assets/tests` (xUnit v3, 67 tests; only `OrdersApiTests` needs Docker, the other 60 run without it in about 10 s):

| File | Covers |
|---|---|
| `ResilientHttpClientTests` | Retries for 5xx, none for 4xx or POST without a key, same key and body on retry, `Retry-After` above and below the cap, attempt timeout, open circuit, concurrency limit, retries disabled, startup validation (Polly's 10 ms to 1 day limits included), idempotency key format |
| `DependencyPipelineTests` | Transient versus permanent failures, caller cancellation, attempt timeout, open circuit with `RetryAfter`, keyed service, `TransientFailures` classification (a caller's cancellation over a socket read is not transient; `HttpClient.Timeout` is) |
| `ResilientBackgroundServiceTests` | Backoff growth and reset, no delay after work, `Degraded` health, prompt stop |
| `SaveChangesOnceTests` | Plain retry duplicates; verified commit, repeated operation, concurrent delivery, scopes |
| `DatabaseOutageTests` | Npgsql and SqlClient against refused and silent sockets with EF Core retries |
| `CacheOutageTests` | `HybridCache` over Valkey down: default backlog versus fail fast |
| `OrdersApiTests` | The sample: idempotent PUT over a flaky dependency, repeat and conflict, 503 with `Retry-After` and an open circuit, a 4xx from the dependency is a 500 without `Retry-After`, outbox worker through sender failures, probes healthy with the circuit open (PostgreSQL in Testcontainers, Docker) |
