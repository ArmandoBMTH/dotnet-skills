# Sources and verified behavior

## Verification environment

.NET SDK 10.0.404 on macOS; Microsoft.Extensions.Http.Resilience 10.11.1, Polly 8.9.1, EF Core 10.0.15, Npgsql 10.0.4,
Microsoft.Data.SqlClient 6.1.7, StackExchange.Redis 3.5.0, Microsoft.Extensions.Caching.Hybrid 10.11.1, xUnit v3 4.0.3.
The kit, the sample and the tests build with warnings as errors (`latest-recommended` analyzers, code style enforced);
the tests passed three runs in a row, also with every CPU core busy (the 60 that need no Docker; `OrdersApiTests`
moved to PostgreSQL in Testcontainers afterwards and runs where Docker is available) (an earlier version of the
worker tests failed once under load; they now advance the fake clock only while a timer is pending).

## Behavior verified by running code

| Behavior | Where |
|---|---|
| Standard handler defaults: 1,000 concurrent requests, 30 s total, 3 retries exponential with jitter from 2 s, honors `Retry-After`, circuit 10 % / 100 calls / 30 s / 5 s, 10 s per attempt | Options printed from a new `HttpStandardResilienceOptions` |
| `SocketsHttpHandler.ConnectTimeout` and `PooledConnectionLifetime` infinite; `HttpClient.Timeout` 100 s | Printed defaults |
| Npgsql `Timeout` 15 s, `Command Timeout` 30 s, keepalive off; SqlClient `Connect Timeout` 15 s, `ConnectRetryCount` 1, `ConnectRetryInterval` 10 s | Printed defaults |
| StackExchange.Redis 3.5.0: `abortConnect` true, timeouts 5,000 ms, `connectRetry` 3, `keepAlive` 60 s, exponential reconnect, default backlog | Printed defaults |
| A pipeline from `AddResiliencePipeline` takes the `TimeProvider` registered in the container: with a clock that never fires, its first retry never ran | Experiment |
| `HostOptions.ShutdownTimeout` 30 s; `BackgroundServiceExceptionBehavior.StopHost` (the default since .NET 6) | Printed defaults; [breaking change notice](https://learn.microsoft.com/en-us/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling) |
| `SqlException.IsTransient` not implemented (base `DbException`); `NpgsqlException` implements it | Reflection |
| Kit client: 503 → 503 → 200 retried for GET; POST without key once; POST with key retried with the same key and body; 400/401/404/409 not retried; `Retry-After` 120 s returned at once, 1 s waited | `ResilientHttpClientTests` |
| Kit client: slow attempt cut at 300 ms and retried; circuit open → `BrokenCircuitException` without reaching the stub; concurrency limit 1 → `RateLimiterRejectedException`; `MaxRetryAttempts` 0 → one attempt | `ResilientHttpClientTests` |
| Invalid options (attempt ≥ total, sampling < 2 × attempt, connect > attempt, relative base address, 50 retries) fail validation; in the sample host, an attempt timeout below the default connect timeout stopped startup | `ResilientHttpClientTests`, first sample test run |
| Polly rejects `MaxRetryAttempts = 0` (`ValidationException`); the kit omits or declines retries instead | First test run of `DependencyPipelineTests` |
| Dependency pipeline: transient retried, permanent and caller-canceled not retried, attempt timeout cancels the operation's token, circuit opens with `RetryAfter`, keyed service | `DependencyPipelineTests` |
| EF Core + Npgsql, connection refused: query, `SaveChanges`, `ExecuteDelete`, `ExecuteUpdate`, `SqlQueryRaw` retried; `ExecuteSqlRaw` and `BeginTransaction` not | `DatabaseOutageTests`, experiment |
| EF Core + Npgsql, silent server, `Timeout=1`, 2 retries: 3–8 s in total | `DatabaseOutageTests` |
| EF Core + SqlClient: 10061 (refused) and -2 (connect timeout) not retried by default; retried when added to `errorNumbersToAdd`; with -2 added and `Connect Timeout=2`, three attempts took 16 s | `DatabaseOutageTests`, experiment |
| EF Core retry delays: 0 ms before the first retry, then the configured cap (200 ms) | Experiment logs (`ExecutionStrategyRetrying`) |
| Npgsql transient SQLSTATEs: `40001`, `40P01`, `53300`, `57P01`, `57P03`, `55P03`, `08006`, `08001`; not: `23505`, `42P01`, `57014`, `25P02` | `PostgresException.IsTransient` |
| Lost commit acknowledgment: plain retry inserts twice; `SaveChangesOnceAsync` once; repeated operation → `false`; concurrent delivery → `false` | `SaveChangesOnceTests` |
| `HybridCache` + Valkey refusing connections: default backlog ≈ 6 s per miss (5 s command timeout), `FailFast` 0–1 ms after the first call; values from the factory, no exception; silent server alike | `CacheOutageTests`, experiment |
| Worker: backoff 0.5–1 s, 1–2 s, 2–4 s; reset after success; no wait after work; `Degraded` after the tolerance; stop during backoff returns promptly | `ResilientBackgroundServiceTests` |
| Sample: one order and one reservation key across retries; repeat → 200; other content → 409; inventory down → 503 + `Retry-After` + Problem Details, then no calls once the circuit opens; notification sent once after two sender failures; liveness and readiness healthy with the circuit open | `OrdersApiTests` |
| `RemoveAllResilienceHandlers()` is experimental in 10.11.1 (`EXTEXP0001` fails a build with warnings as errors); the snippets of the references compile against the kit and the sample | Docs harness build |
| Sample: a 400 from the inventory service answers 500 without `Retry-After` (not an outage) | `OrdersApiTests` |
| `TransientFailures`: `TaskCanceledException` → `IOException` → `SocketException` (a caller's cancellation) is not transient; a cancellation wrapping `TimeoutException` (`HttpClient.Timeout`) is | `DependencyPipelineTests` |
| Polly rejects attempt timeouts under 10 ms and break or sampling durations over 1 day at the first request; the kit's validators reject them at startup | `ResilientHttpClientTests`, independent review |
| Standard hedging handler defaults: one hedged attempt after 2 s, 30 s total | Printed `HttpStandardHedgingResilienceOptions` (independent review) |
| A single `SqliteConnection` shared by the worker and requests produced 500s; one connection per context fixed it | First sample test run |

## From source code

- EF Core 10 `ExecutionStrategy`: 6 retries and 30 s cap by default; delay (2ⁿ − 1) × 1 s × [1, 1.1), capped.
- EF Core 10 `SqlServerTransientExceptionDetector`: the list of transient numbers; `-2` is commented out.
- Polly changelog: 8.6.6 (scheduled task executor deadlock), 8.7.0 (caller cancellation in hedging and timeout),
  8.8.1 (circuit breaker and `ExecutionContext`), 8.9.0 (`net10.0` target).
- `Microsoft.Extensions.Resilience` 10.11.1 nuspec: depends on Polly 8.4.2; adds `error.type`, `request.name`,
  `request.dependency.name` tags.

## Documentation

- [Build resilient HTTP apps](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience) — standard and
  hedging handlers, defaults, `DisableForUnsafeHttpMethods`, dynamic reload, known issues (gRPC client factory).
- [Introduction to resilient app development](https://learn.microsoft.com/en-us/dotnet/core/resilience/) —
  `Microsoft.Extensions.Resilience`, enrichment.
- [EF Core connection resiliency](https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-resiliency) —
  execution strategies, transactions, commit failure options.
- [Polly documentation](https://www.pollydocs.org/) — strategies, defaults, anti-patterns, telemetry, chaos strategies,
  dependency injection.
- [StackExchange.Redis configuration](https://stackexchange.github.io/StackExchange.Redis/Configuration) — options,
  `ReconnectRetryPolicy`, `BacklogPolicy`, heartbeat.
- [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110) — safe and idempotent methods (9.2), `Retry-After` (10.2.3).
- [The Idempotency-Key HTTP Header Field](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/) — IETF draft.
- [Request timeouts middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/timeouts) and
  [health checks](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks) in ASP.NET Core.
- [Toxiproxy](https://github.com/Shopify/toxiproxy) — proxy, toxics and HTTP API.
