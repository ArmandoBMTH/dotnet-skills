# Integration tests

Integration tests run the real composition of the application, the real HTTP pipeline and the real
infrastructure (database, cache, broker) in Docker, and replace only what the test cannot control.
They catch the bugs unit tests cannot: SQL translation, constraints, serialization, authorization,
configuration and dependency injection.

## Contents
- [The HTTP pipeline](#the-http-pipeline)
- [Configuration](#configuration)
- [Databases](#databases)
- [Authentication](#authentication)
- [Other services](#other-services)
- [Background work](#background-work)
- [Caches and brokers](#caches-and-brokers)
- [What to assert](#what-to-assert)
- [Fixtures and parallelism](#fixtures-and-parallelism)
- [What not to do](#what-not-to-do)

## The HTTP pipeline

`WebApplicationFactory<TEntryPoint>` (`Microsoft.AspNetCore.Mvc.Testing` 10.0.x, MIT) starts the
application in memory and returns an `HttpClient` wired to it. Since .NET 10, a source generator
makes the top-level-statements `Program` class public, so `public partial class Program { }` is no
longer needed (an analyzer suggests removing it).

`TestApplicationFactory<TEntryPoint>` (in `assets/code/Web`) adds what nearly every test suite needs:

| Member | Replaces | Why |
|---|---|---|
| `Clock` (`FakeTimeProvider`) | The registered `TimeProvider` | Expirations, deadlines and schedules become testable; starts at a fixed instant |
| `OutboundHttp` (`StubHttpMessageHandler`) | The primary handler of **every** `HttpClient` from `IHttpClientFactory` | No test reaches a real external service; even clients that configure their own handler are stubbed (verified) |
| `AddTestAuthentication()` | The default authentication scheme | Real authorization without tokens ([Authentication](#authentication)) |
| `WithSetting(key, value)` | Configuration values | Connection strings and URLs for the test run |
| `ValidateScopes`, `ValidateOnBuild` | — | Enabled as in Development: a captive dependency fails the test instead of production (verified) |
| `ConfigureTestServices(services)` | Anything else, in a subclass | Last registration wins |

```csharp
public class OrdersApiFactory(string connectionString) : TestApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        WithSetting("ConnectionStrings:Orders", connectionString);
        WithSetting("Payments:BaseUrl", "https://payments.test/");
        base.ConfigureWebHost(builder);
    }
}
```

Share one factory per test class (`IClassFixture<T>`) or collection: building the host is the
expensive part; creating clients is cheap.

## Configuration

- `WithSetting` uses `IWebHostBuilder.UseSetting`: the value is visible to `Program.cs`, also when it
  reads `builder.Configuration` before `Build()` (verified with .NET 10).
- The factory sets the environment to `Testing`: `appsettings.Testing.json` can hold non-secret
  test values; secrets never go in test files (use container-generated passwords).
- One test that builds the host proves configuration binding and `ValidateOnStart` options; it
  happens implicitly in every integration test.

## Databases

Run the production engine in Docker with Testcontainers (MIT); reset the data between tests with
Respawn (Apache-2.0).

| Approach | Use | Avoid because |
|---|---|---|
| **Container per test run + Respawn reset per test** (the kit) | Default | — |
| Transaction per test, rolled back | Code that never commits its own transaction | Most application code commits (EF `SaveChanges`), and the HTTP request runs on another connection |
| New database per test | Tests that change the schema | Seconds per test |
| EF Core InMemory provider | Never for data behavior | No SQL, no constraints, no transactions, different query semantics (Microsoft discourages it for testing) |
| SQLite in place of SQL Server/PostgreSQL | Never for data behavior; acceptable for fault injection into EF Core client logic (interceptors, execution strategies), as in `dotnet-resilience` | Different SQL dialect, types and constraint behavior |

```csharp
public sealed class OrdersDatabase : PostgreSqlContainerFixture // or SqlServerContainerFixture
{
    protected override async Task CreateSchemaAsync(string connectionString, CancellationToken cancellationToken)
    {
        DbContextOptions<OrdersDbContext> options = new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql(connectionString).Options;
        await using OrdersDbContext db = new(options);
        await db.Database.MigrateAsync(cancellationToken); // also proves that every migration applies
    }
}
```

- `ResetAsync()` deletes rows in foreign-key order and keeps `__EFMigrationsHistory`; keep seeded
  reference data with `TablesToIgnore` in an override of `CreateRespawnerOptions()`.
- Reset at the **start** of each test, never at the end: a failed test leaves its data for inspection.
- Pin images to an exact tag with the production major version: `postgres:18.7-alpine`,
  `mcr.microsoft.com/mssql/server:2025-CU9-ubuntu-24.04` (Developer edition, Microsoft license:
  development and tests only), `valkey/valkey:9.2.1`.
- Worth testing against the database: queries with filters and paging, unique and foreign-key
  violations mapped to 409/422, concurrency tokens (`rowversion`, `xmin`) mapped to 409, concurrent
  requests competing for the same row, migrations, and anything with raw SQL.

## Authentication

`TestAuthHandler` authenticates a request from headers and becomes the default scheme; the
application's policies, roles and resource checks stay real.

```csharp
using HttpClient alice = factory.CreateClientAs(TestUser.Create("alice"));
using HttpClient admin = factory.CreateClientAs(TestUser.Create("root", "admin"));
using HttpClient anonymous = factory.CreateClient(); // no header: stays anonymous, so 401 is testable
```

- Policies that name their schemes (`policy.AuthenticationSchemes.Add("Bearer")`) keep using them;
  add `TestAuthHandler.SchemeName` to those policies in `ConfigureTestServices`.
- Test token validation itself (issuer, audience, lifetime) only if you wrote custom validation code or
  changed the defaults; JWT validation is the framework's. APIs protected with Auth0 (`dotnet-auth0`) change
  them, so that skill signs real tokens with a local key (`Auth0TestTokens`) and tests validation and
  policies together. Feature tests of such an API use the same tokens: `TestAuthHandler` emits only
  `sub` and `roles` (the claim names of the hardened JWT setup in `dotnet-owasp-security`), while that kit also
  reads `azp`, `permissions` and a namespaced roles claim, so its policies would refuse every `TestAuthHandler` user.
- **One test protects every endpoint** from a forgotten `RequireAuthorization()`: enumerate
  `EndpointDataSource` and assert each API endpoint has `IAuthorizeData` metadata
  (`ApiPipelineTests.Endpoints_EveryApiRoute_RequiresAuthorization` in `assets/tests`). With fallback and
  default policies that require an authenticated user (`dotnet-auth0`), endpoints are protected without
  that metadata: assert instead that only the expected endpoints carry `IAllowAnonymous`. Then write one
  test per policy (who is allowed, who gets 403), not one per endpoint.

## Other services

Calls to services you do not run (other teams, third parties) are answered by `OutboundHttp`:

```csharp
factory.OutboundHttp
    .On(HttpMethod.Get, "/rooms/*", HttpStatusCode.OK)                   // default for every room
    .On(HttpMethod.Get, $"/rooms/{unknownRoom}", HttpStatusCode.NotFound); // last match wins

// ... act ...

Assert.Single(factory.OutboundHttp.Requests, request => request.RequestUri.AbsolutePath == $"/rooms/{unknownRoom}");
```

- A request without a route throws, so the test fails instead of calling a real service.
- Test the responses your code handles differently: success, 404, the error your code maps to a
  domain error, and a 5xx or timeout when resilience behavior (retry, fallback) is specified.
- Assert the outbound request (path, body) only when the request shape is the contract (a payment
  amount, an idempotency key), not for every call.
- **WireMock.Net** (Apache-2.0) runs a real HTTP server: use it when the test needs real sockets
  (timeouts, TLS, a client outside `IHttpClientFactory`).
- Contracts: when the other team publishes an OpenAPI document or example payloads, keep a copy of
  the payloads you depend on and deserialize them in a test, so a format change is visible.

## Background work

Hosted services, outbox dispatchers and consumers run asynchronously; never wait with a fixed delay.

| Situation | Technique |
|---|---|
| The work is triggered by time (`PeriodicTimer`, `Task.Delay` with `TimeProvider`) | `factory.Clock.Advance(...)`, then assert |
| The work runs as soon as it can (queue, channel, broker) | `await Eventually.AssertAsync(async () => { ... }, TimeSpan.FromSeconds(10))` |
| The logic of a handler | Call the handler directly in a unit or integration test; the hosting loop needs one test |

`Eventually` retries the assertion with backoff and fails with the last assertion error after the
timeout; it returns as soon as the condition holds.

## Caches and brokers

- Valkey (Redis-compatible): `Testcontainers.Redis` with the `valkey/valkey` image; see
  `ValkeyContainerFixture` in the `dotnet-redis-patterns` skill.
- Brokers: Testcontainers modules exist for RabbitMQ, Kafka, Azure Service Bus emulator and others;
  test consumers against the real broker when ordering, redelivery or dead-lettering matters, and
  call handlers directly for their logic.
- `HybridCache`/`IDistributedCache`: test invalidation across two hosts (two factories on the same
  Valkey), not that a value is cached.

## What to assert

| Assert | Not |
|---|---|
| Status code and `Content-Type` (`application/problem+json` for errors) | The full response text |
| The fields the behavior sets, and error codes (`errorCodes`, field keys in `errors`) | Error message wording |
| Stored state through the API (`GET` after `POST`) or a fresh `DbContext` | Tracked entities from the same context (they hide mapping bugs) |
| Messages or outbound requests that are the contract | Every internal call |
| Invariants under concurrency (exactly one winner) | Timing |

## Fixtures and parallelism

- xUnit v3 runs **test collections** in parallel and tests inside a collection sequentially. Tests
  that share a database go into one collection (`[Collection]` + `ICollectionFixture<T>`), so resets
  never race.
- Independent collections (different databases or containers) run in parallel; a container per
  collection costs a few seconds each and buys parallelism.
- `[assembly: AssemblyFixture(typeof(T))]` shares one fixture across the whole test assembly.
- Never order tests or let one test depend on another's data. The shared clock only moves forward:
  compute instants relative to `factory.Clock.GetUtcNow()`.

## What not to do

- Mocking `DbContext`, repositories over EF or `IQueryable` "to avoid the database".
- Repeating every validation rule through HTTP once the validator has unit tests: one request proves
  the wiring.
- Real network calls to third-party sandboxes in the regular suite (slow, flaky, rate-limited);
  keep them, if at all, in a separate scheduled job.
- `Thread.Sleep`/`Task.Delay` waiting for background work.
- A new `WebApplicationFactory` per test, or a new container per test.
- Sharing one `HttpClient` with per-test headers between tests that run in parallel.
