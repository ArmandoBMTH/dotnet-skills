# Test quality

## Contents
- [Coverage](#coverage)
- [Mutation testing](#mutation-testing)
- [Checking a single test by breaking the code](#checking-a-single-test-by-breaking-the-code)
- [Flaky tests](#flaky-tests)
- [Test smells](#test-smells)
- [Review checklist](#review-checklist)

## Coverage

Coverage says which lines ran during the tests, not whether any test would notice them being wrong.
A test without assertions produces the same coverage as a good one.

- **Use it as a flashlight**: look for risky code with zero coverage (a rule, a calculation, an error
  path) and decide with [what-to-test.md](what-to-test.md) whether it deserves a test.
- **Do not use a global percentage as a target**: teams then test getters and mappings to reach it.
  If a gate is required, apply it to **changed lines in critical projects**, with a modest threshold,
  and review exceptions instead of writing filler tests.
- Exclude generated code, `Program.cs`, migrations and DTO projects from the report: they inflate or
  deflate the number without meaning.

coverlet (MIT) with Microsoft.Testing.Platform:

```xml
<PackageReference Include="coverlet.MTP" Version="10.1.1" />
```

```bash
dotnet test --project tests/MyApp.Tests.Unit --coverlet --coverlet-output-format cobertura --coverlet-include "[MyApp.Domain]*"
```

The Cobertura file goes to `TestResults/` and any report viewer (CI, ReportGenerator) can read it.
`Microsoft.Testing.Extensions.CodeCoverage` is free to use but under Microsoft's proprietary
library license, not a permissive one: prefer coverlet under this skill's policy.

## Mutation testing

Mutation testing measures whether the tests **detect** bugs: the tool changes the code (`>` to `>=`,
`&&` to `||`, removes a statement, negates a condition), runs the tests for each change ("mutant"),
and reports the mutants that no test caught ("survivors").

| Result | Meaning | Action |
|---|---|---|
| Killed | A test failed: the tests protect this behavior | — |
| Survived | No test noticed the change | Add a missing boundary or assertion, **or** accept it if the mutated code does not matter (logging, defaults) |
| No coverage | No test ran the code | Decide with the four questions whether it needs a test |
| Timeout | The mutant caused an infinite loop | Counted as detected |

Stryker.NET (Apache-2.0), run on critical modules, not on the whole solution:

```bash
dotnet new tool-manifest
dotnet tool install dotnet-stryker --version 5.2.0
cd tests/MyApp.Tests.Unit
dotnet stryker --project MyApp.Domain.csproj --test-runner mtp --mutate "**/Pricing/**/*.cs" --reporter html --reporter progress
```

- `--test-runner mtp` runs xUnit v3 projects on Microsoft.Testing.Platform (preview in Stryker.NET 5;
  the default `vstest` runner needs `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`).
- `--since:main` mutates only the files changed since a branch: practical on pull requests.
- Thresholds (`"thresholds": { "high": 80, "low": 60, "break": 50 }` in `stryker-config.json`)
  fail the run below `break`; set them per module from a first measurement, not from a slogan.
- Mutation testing is slow (it runs the suite once per mutant): schedule it nightly or weekly, or limit
  it to changed files, and run it on unit tests of domain code, where it pays off most.

## Checking a single test by breaking the code

Without a tool, check a new test the same way once: change the condition it protects (`>` to `>=`,
remove the check), run the test, confirm it fails with a clear message, restore the code. A test that
still passes protects nothing. The tests of `assets/tests` were checked like this: removing
`RequireAuthorization()` fails the authorization tests; dropping the UTC conversion or widening the
booking window by one tick fails the corresponding unit tests.

## Flaky tests

A flaky test passes and fails without code changes. It teaches the team to ignore red builds, which
is worse than having no test.

| Cause | Fix |
|---|---|
| Fixed waits (`Task.Delay`, `Thread.Sleep`) racing background work | `Eventually.AssertAsync`, or advance `FakeTimeProvider`. The kits of other skills ship self-contained tests: they poll in a loop bounded by a deadline instead, marked `audit-tests: ignore TS004` with the reason |
| Real clock (`DateTime.UtcNow`) near a boundary (midnight, end of month) | Inject `TimeProvider`; fixed instants in tests |
| Shared data between tests running in parallel | Unique keys per test, one collection per shared database, reset at the start |
| Order dependency (a test needs data from another) | Each test arranges its own data |
| Static mutable state (caches, singletons, `Environment` variables) | Instance state per factory; avoid statics in production code |
| Culture and time zone of the machine | Invariant culture in formatting; explicit offsets (`DateTimeOffset`, UTC) |
| Unordered collections asserted in order | Sort, or assert as a set (`Assert.Equivalent`) |
| External services or the internet | Stubs; containers for infrastructure |
| E2E without web-first assertions | `Expect(locator).To...Async`, role-based locators |
| Resource limits on CI agents (ports, containers) | Dynamic ports (Testcontainers default), fewer parallel collections |

Policy:

1. The day a flaky test is seen, quarantine it (`[Fact(Skip = "Flaky: <issue link>")]` or a trait
   excluded in CI) and open an issue.
2. Fix the cause within a week, or delete the test and write a deterministic one.
3. Never add automatic retries to hide flakiness in unit or integration tests. Retries are acceptable
   only for E2E against shared environments, and every retry is reported.

## Test smells

| Smell | Why it hurts | Audit rule |
|---|---|---|
| Test without assertions | Passes whatever the code does | TS001 |
| Only `Received()`/`Verify()` assertions | Restates the implementation | TS002 |
| `Thread.Sleep`/`Task.Delay` | Slow and flaky | TS003, TS004 |
| `DateTime.Now`/`UtcNow` in tests | Flaky near boundaries | TS005 |
| EF Core InMemory provider | Lies about SQL behavior | TS006 |
| Mocked `DbContext`/`DbSet`/`IQueryable` | Lies about queries | TS007 |
| `.Result`/`.Wait()`, `async void` | Deadlocks, lost exceptions | TS008, TS009 |
| Reflection into private members | Coupled to the implementation | TS010 |
| Skipped without a reason or issue | Dead tests nobody owns | TS011 |
| `Assert.True(true)`, `Assert.NotNull` as the only assertion | Asserts nothing | TS012 |
| Commercial or SponsorLink packages | License policy | TS013 |
| Many substitutes in one class | Too many responsibilities; belongs in an integration test | TS014 |

## Review checklist

For every test in a pull request:

- [ ] It answers yes to the four questions of [what-to-test.md](what-to-test.md).
- [ ] It sits at the cheapest level that catches the bug, and no other test checks the same thing.
- [ ] Its name states method, scenario and expected behavior.
- [ ] It asserts outcomes, not calls; the assertion would fail for a plausible bug.
- [ ] It controls time, randomness and external services; no sleeps.
- [ ] It arranges its own data and can run alone, in any order, in parallel with other collections.
- [ ] It was seen failing (bug fix written first, or the code broken once on purpose).
- [ ] The deliberately untested parts are stated in the pull request or a comment.
