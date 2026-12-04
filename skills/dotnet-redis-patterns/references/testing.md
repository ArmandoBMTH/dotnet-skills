# Testing Redis patterns

## A real Valkey server with Testcontainers

Mocks of `IDatabase` cannot prove atomicity, expiry or Lua scripts. The tests run against the same
engine as production: Valkey in a Docker container started by Testcontainers
(`Testcontainers.Redis` 4.17.0, MIT). Requirements: Docker running on the machine or CI agent.

`assets/tests/ValkeyContainerFixture.cs` starts one container per test class and exposes a connection:

```csharp
public const string Image = "valkey/valkey:9.2.1";
private readonly RedisContainer _container = new RedisBuilder(Image).Build();

await _container.StartAsync();
Configuration = $"{_container.GetConnectionString()},abortConnect=false";
Connection = await ConnectionMultiplexer.ConnectAsync(Configuration);
```

- Pin the image tag (never `latest`) and keep it at the major version used in production.
- Without Docker the tests fail with `DockerUnavailableException`; CI agents need Docker (for
  example GitHub Actions `ubuntu-latest`).
- The full command set is available, including Streams.

## What to test

| Area | Tests in `assets/tests` |
|---|---|
| Locks | Exclusive acquisition, increasing fencing tokens, hash-tagged keys, unlimited and bounded waits, release lets the next owner in, renewal keeps a lock longer than its lease, a lost lock cancels `LostToken` and its dispose does not delete the new owner's lock, an unreachable server cancels `LostToken` within the lease and dispose does not throw |
| Claims | Free claim, conflict with holder and expiry, re-entrant renewal, release by another user refused, release by owner, claim after expiry and renewal by the former owner refused, a key without expiry reported consistently |
| Idempotency | Started then in progress, completed returns the stored response (even with a pipe character in it), key reused with another payload, abandon allows a retry, processing timeout frees the key, a stale attempt can neither abandon nor complete a newer one, invalid retention rejected |
| Cache | Two application instances (two service providers on the same server): `RemoveAsync` and `RemoveByTagAsync` do not reach the other instance; the invalidation bus does, for keys and tags; wildcard and malformed messages are ignored; the bus does not block startup while the server is down |

## Techniques

- **Unique keys per test** (`Guid` resource identifiers) so tests can run in parallel on one server.
- **Short real durations** (1 second leases and claims) for expiry tests; Redis expiry uses the
  server clock, so `FakeTimeProvider` cannot speed it up.
- **Poll instead of sleeping** for asynchronous effects: wait for the subscriber count of the
  invalidation channel (`SubscriptionSubscriberCountAsync`), read until the new value appears, await
  `LostToken` with a limit. Fixed waits remain only where elapsed time is the behavior (expiry on the
  server clock) or to prove that nothing happens; each one carries an `audit-tests: ignore TS004`
  comment with its reason (the `dotnet-testing` skill's audit).
- **A prefix per test** (`tests-{Guid}`) in the cache tests gives each test its own keys and channel.
- **Simulate a lost lock** by deleting the key from the test and letting another owner acquire it;
  simulate an unreachable server with a second container
  (`ValkeyContainerFixture.StartDisposableContainerAsync`) stopped in the middle of the test.
- **Two instances**: build two `ServiceProvider`s with `AddRedisPatterns` and the same server, and
  start their hosted services.
- With the .NET 10 SDK, run xUnit v3 test projects with `dotnet run`, or enable
  Microsoft.Testing.Platform in `global.json` for `dotnet test`.
- The test files rely on a global `using Xunit;` (`<Using Include="Xunit" />` in the test project), as in
  the other skills.
