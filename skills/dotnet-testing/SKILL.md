---
name: dotnet-testing
description: Decides what is worth testing and writes, reviews and prunes automated tests for C# 14 / .NET 10 applications - unit tests for logic with branches and boundaries, integration tests with the real HTTP pipeline (WebApplicationFactory) and real databases in Docker (Testcontainers for PostgreSQL, SQL Server and Valkey, Respawn), and a few end-to-end tests of critical journeys with Playwright. Applies explicit value criteria so no test exists only for coverage - what to test, at which level, what never to test, when to delete a test - plus test doubles at the right boundaries (FakeTimeProvider, stubbed outbound HTTP, test authentication), deterministic async tests, flaky-test policy, coverage as a signal, mutation testing and Microsoft.Testing.Platform in .NET 10. Uses only permissive libraries (xUnit v3, NSubstitute, Testcontainers, Respawn, Playwright, coverlet, Stryker.NET). Ships verified test infrastructure, a sample application tested at the three levels, and an audit script for low-value and fragile tests.
when_to_use: Trigger on "unit test", "integration test", "E2E", "end-to-end", "xUnit", "MSTest", "NUnit", "TUnit", "Fact", "Theory", "mock", "Moq", "NSubstitute", "fake", "stub", "WebApplicationFactory", "Testcontainers", "Respawn", "Playwright", "bUnit", "test coverage", "code coverage", "mutation testing", "Stryker", "flaky test", "what should I test", "too many tests", "is this test useful", "test strategy", "test pyramid", "dotnet test", and whenever new behavior is written and needs tests.
argument-hint: "[class, feature, test file, test project or testing question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  csharp-version: "14"
---

# Testing .NET 10 applications

Goal: a **small** suite that catches the regressions that matter, runs fast, never lies and survives
refactoring. Every test must earn its place; a test that exists only for coverage, mirrors the
implementation or fails randomly costs more than it protects, and is removed.

Arguments received: $ARGUMENTS

## Principles

1. **A test earns its place.** Write it only when the answer to all four is yes
   ([references/what-to-test.md](references/what-to-test.md)):
   - **Breakable**: a realistic change could break this behavior (branches, boundaries, rules,
     integration points), not only a typo the compiler catches.
   - **Matters**: someone would notice: users, data, money, security or another system's contract.
   - **Not already proven**: no other test, compiler check or framework guarantee covers it.
   - **Survives refactoring**: it checks observable behavior through a public surface, not how the
     code is written.
2. **Cheapest level that can catch the bug.** Logic → unit test. Anything that crosses a process
   boundary (SQL, HTTP pipeline, serialization, authorization, configuration, DI) → integration test
   with the real component. A handful of critical user journeys → end-to-end
   ([references/test-strategy.md](references/test-strategy.md)).
3. **Real dependencies over mocks.** Replace only what the test cannot control or run: the clock,
   other teams' services, randomness, the identity provider. Never mock `DbContext`, `IQueryable`,
   `HttpClient` or your own value objects; run the real database in Docker.
4. **Deterministic or deleted.** No sleeps, no real clock, no shared mutable state, no order
   dependency, no external network. A flaky test is quarantined the day it is seen and fixed or
   deleted within a week.
5. **A failing test says what broke.** One behavior per test, named
   `Method_Scenario_ExpectedBehavior`; assertions on outcomes (return values, responses, stored
   state), not on calls.
6. **Coverage is a flashlight, not a target.** Use it to find untested risky code; measure test
   strength on critical modules with mutation testing ([references/test-quality.md](references/test-quality.md)).
7. **Every production bug gets one regression test** at the lowest level that reproduces it.
8. **Permissive licenses only**: xUnit v3 (Apache-2.0), NSubstitute (BSD-3-Clause), Testcontainers
   (MIT), Respawn (Apache-2.0), Playwright (MIT), coverlet (MIT), Stryker.NET (Apache-2.0). Never
   FluentAssertions 8+ (commercial) ([references/libraries.md](references/libraries.md)).

## Worth a test / not worth a test

| Worth a test | Not worth a test |
|---|---|
| Business rules with branches, boundaries and combinations (exactly at a limit, one past it) | Auto-properties, getters/setters, record and DTO constructors |
| Calculations: money, rounding, dates, time zones, units | One-to-one mappings without logic (covered by one API round trip) |
| State transitions and who may perform them (authorization) | Framework behavior: EF saves, DI resolves, `[Required]` works, routing matches |
| Parsing, validation and normalization of external input | Private methods directly (test them through the public method) |
| Database constraints, concurrency, transactions, migrations on the real engine | Calls between your own classes (`Received(1).SaveAsync()` as the only assertion) |
| The HTTP contract: status codes, problem details, serialization of public DTOs | Log statements (unless the log is a requirement, such as an audit trail) |
| Calls to other services: request shape and handling of their failures | Constants, enums, configuration classes, generated code |
| Each critical user journey, once, end to end | Every rule again through HTTP or the browser once unit tests cover it |
| A bug that reached production | Third-party libraries and the .NET runtime |

## Choosing the level

| The bug would be in... | Level | Reference |
|---|---|---|
| A rule, calculation or state machine in plain C# | Unit | [unit-tests.md](references/unit-tests.md) |
| A query, constraint, transaction, migration or concurrency | Integration with the real database (Testcontainers) | [integration-tests.md](references/integration-tests.md#databases) |
| Routing, binding, validation responses, authorization, serialization, DI wiring | Integration with `WebApplicationFactory` | [integration-tests.md](references/integration-tests.md#the-http-pipeline) |
| A call to another team's service | Integration with a stubbed handler; contract checked once | [integration-tests.md](references/integration-tests.md#other-services) |
| Page + JavaScript + API + database working together | End-to-end with Playwright, critical journeys only | [e2e-tests.md](references/e2e-tests.md) |
| The deployed environment (configuration, secrets, network) | A few smoke tests after deployment | [e2e-tests.md](references/e2e-tests.md#smoke-tests-after-deployment) |

## Workflow

- [ ] 1. **List the behaviors** of the change and rank them by impact and likelihood of breaking.
- [ ] 2. **Filter** with the four questions; write down what you deliberately do not test and why.
- [ ] 3. **Place each behavior** at the cheapest level that catches it (table above).
- [ ] 4. **Write the test first when fixing a bug**: it must fail before the fix.
- [ ] 5. **Use the shared infrastructure**: `TestApplicationFactory`, the database fixtures and the HTTP
      stub of `assets/code` (`install-testing-kit.sh`).
- [ ] 6. **Check that each new test can fail**: break the code on purpose once (or run Stryker.NET on
      the module); a test that still passes is deleted or fixed.
- [ ] 7. **Run** with `dotnet test` (Microsoft.Testing.Platform, [references/running-tests.md](references/running-tests.md)).
- [ ] 8. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-tests.sh <path>`.

## Example: one rule, three levels, no duplication

```csharp
// Unit: the boundary of the rule (fast, exhaustive).
[Fact]
public void Create_SlotOneHourBeyondTheBookingWindow_FailsWithSlotTooFarAhead() =>
    Booking.Create(s_roomId, "user-1", s_now + Booking.BookingWindow + Booking.SlotLength, s_now)
        .ShouldFailWith(BookingErrors.SlotTooFarAhead);

// Integration: only what the database adds (one winner under concurrency).
[Fact]
public async Task Book_SameSlotConcurrently_ExactlyOneRequestWins()
{
    HttpResponseMessage[] responses = await Task.WhenAll(clients.Select(client => BookAsync(client, slot)));
    Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
}

// End-to-end: the journey a user would notice first, once.
[Fact]
public async Task BookingASlot_ShowsTheConfirmation_AndTheSameSlotCannotBeBookedAgain() { /* Playwright */ }
```

The booking window is **not** tested again through HTTP or the browser: one validation test proves
the rules are wired to the API ([assets/tests](assets/tests)).

## What not to do

- Tests written to raise coverage, or a coverage percentage as a merge gate on its own.
- Mock-heavy tests that restate the implementation (`Received(1)` chains) and break on every refactor.
- EF Core InMemory provider (no SQL, no constraints, no transactions) or SQLite in place of the
  production engine for tests that check data behavior. (Fault injection into EF Core's client-side logic, such as a
  lost commit acknowledgment through an interceptor, may use SQLite: the engine is not what is tested.)
- `Thread.Sleep`/`Task.Delay` to wait for something; `DateTime.Now`/`UtcNow` in code under test.
- Tests that depend on order, share mutable static state or need a manual setup step.
- Asserting exception messages, log texts or the whole JSON when one field matters.
- Retrying flaky tests silently in CI instead of fixing them.
- One E2E test per rule, or E2E tests for what an integration test proves faster.
- `[Fact(Skip = ...)]` without a linked issue; commented-out tests.
- FluentAssertions 8+ (commercial license), Moq 4.20.0 (shipped SponsorLink) and other non-permissive tools.

## Related skills

- `csharp-result-pattern`: `ShouldBeSuccess`, `ShouldFailWith`, `ShouldFailWithCodes` assertions.
- `dotnet-problem-details`: asserting error responses.
- `dotnet-input-validation`: validators worth testing (rules) versus framework validation (not).
- `entity-framework-core`: migrations, constraints and concurrency tokens to test on the real engine.
- `dotnet-redis-patterns`: Valkey with Testcontainers (`ValkeyContainerFixture`).
- `csharp-coding-standards`: naming and conventions of test code; `csharp-design-patterns`: license policy.
- `dotnet-opentelemetry`: testing correlation and propagation with in-memory exporters (process-wide listeners).
- `dotnet-server-sent-events`: reading live streams with `ResponseHeadersRead` and a deadline on every read.
- `dotnet-auth0`: authorization and feature tests with locally signed Auth0-shaped tokens instead of
  `TestAuthHandler` (that kit reads `sub`, `azp` and `permissions`, which the handler does not emit).
- `dotnet-resilience`: fault tests worth writing (stub handler under the real pipeline, refused and silent sockets,
  lost commit acknowledgments, Toxiproxy) and `FakeTimeProvider` for workers.
- `dotnet-clean-architecture`: the test layout of a modular monolith, architecture tests, and platform fixtures built on
  this kit (`tests/Testing`).

## References

- [references/what-to-test.md](references/what-to-test.md) — value criteria, risk ranking, what never to test, when to delete a test.
- [references/test-strategy.md](references/test-strategy.md) — levels and proportions by application type, project layout, CI stages, time budgets.
- [references/unit-tests.md](references/unit-tests.md) — xUnit v3, naming, test doubles, time, data builders, parameterized and property-based tests.
- [references/integration-tests.md](references/integration-tests.md) — `WebApplicationFactory`, Testcontainers, Respawn, authentication, other services, background work.
- [references/e2e-tests.md](references/e2e-tests.md) — Playwright, choosing journeys, locators, isolation, smoke tests, UI components.
- [references/test-quality.md](references/test-quality.md) — coverage, mutation testing, flaky tests, smells, review checklist.
- [references/running-tests.md](references/running-tests.md) — Microsoft.Testing.Platform, filters, parallelism, CI pipeline.
- [references/libraries.md](references/libraries.md) — packages with verified licenses and .NET 10 compatible versions.
- [references/sources.md](references/sources.md) — documentation consulted and facts verified by running code.

## Scripts and assets

- `bash ${CLAUDE_SKILL_DIR}/scripts/audit-tests.sh [path ...] [--strict]` — heuristic audit of test code (TS001-TS014).
- `bash ${CLAUDE_SKILL_DIR}/scripts/install-testing-kit.sh <destination> <namespace> [--postgres] [--sqlserver] [--web] [--tests] [--force]` —
  copies the reusable test infrastructure.
- [assets/code](assets/code) — `TestApplicationFactory`, `TestAuthHandler`, `TestUser`, `StubHttpMessageHandler`, `Eventually`,
  `PostgreSqlContainerFixture`, `SqlServerContainerFixture`.
- [assets/sample](assets/sample) — a small bookings API with a page, used by the example tests.
- [assets/tests](assets/tests) — unit, integration and end-to-end tests of the sample, and tests of the infrastructure (`Kit/`).
