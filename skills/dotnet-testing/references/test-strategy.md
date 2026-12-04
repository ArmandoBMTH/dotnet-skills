# Test strategy

## Contents
- [Levels](#levels)
- [Proportions by application type](#proportions-by-application-type)
- [Which level catches the bug cheapest](#which-level-catches-the-bug-cheapest)
- [Project layout](#project-layout)
- [Time budgets](#time-budgets)
- [CI stages](#ci-stages)
- [Starting with an untested codebase](#starting-with-an-untested-codebase)

## Levels

| Level | Scope | Real | Replaced | Speed | Typical count |
|---|---|---|---|---|---|
| Unit | A class or a small cluster of classes in memory | Everything inside the process boundary | Clock, randomness, ports to external systems | Milliseconds | Many, where logic lives |
| Integration | The application host, or a component with its real infrastructure | HTTP pipeline, DI, database, cache, serialization | Other teams' services, the identity provider, the clock | Tens of milliseconds per test after a container start of seconds | Several per feature |
| End-to-end | The deployed system or the full application through its UI | Browser, page, API, database | Only third-party services you cannot run | Seconds per test | A handful per application |
| Smoke | The deployed environment after a release | Everything | Nothing | Seconds | Two to five |

"Unit" means a unit of **behavior**, not one class per test class: a test that uses three real
domain classes together is still a unit test, and usually a better one.

## Proportions by application type

The classic pyramid (many unit, fewer integration, few E2E) fits code with a lot of logic. When
most of the risk is in integration (CRUD APIs, data pipelines), the "trophy" or "honeycomb" shape
(most tests at integration level) catches more bugs per test. Choose by where the bugs are:

| Application | Where the risk is | Shape |
|---|---|---|
| Rich domain (pricing, scheduling, workflows) | Rules and calculations | Pyramid: many unit tests, integration for persistence and HTTP, a few E2E |
| CRUD or thin API over a database | Queries, constraints, mapping to HTTP | Integration-heavy: few unit tests (only real rules), many API tests against the real database |
| Message consumers and workers | Idempotency, retries, ordering, poison messages | Integration with the real broker or store in Docker; unit for handlers with logic |
| Reusable library (NuGet) | Public API contract, edge cases | Unit-heavy on the public API, including argument validation |
| Blazor or MVC UI | Component logic, forms, journeys | Component tests (bUnit) for logic-bearing components, E2E for journeys |
| Desktop or mobile (MVVM) | View model logic | Unit tests of view models; UI automation only for critical flows |
| Integration hub (calls many services) | Contracts and failure handling | Integration with stubbed services, contract tests or recorded responses |

## Which level catches the bug cheapest

| Bug | Cheapest level |
|---|---|
| Wrong condition, boundary or calculation | Unit |
| LINQ query that fails to translate or returns wrong rows | Integration (database) |
| Missing index, unique constraint or concurrency token | Integration (database) |
| Endpoint without authorization, wrong status code, wrong JSON casing | Integration (HTTP) |
| Missing DI registration or configuration key | Integration (host build) |
| JavaScript or page wiring broken | E2E |
| Wrong environment configuration, expired certificate, closed firewall port | Smoke after deployment |

## Project layout

```text
src/
  MyApp.Api/
  MyApp.Domain/
tests/
  MyApp.Tests.Unit/          // no Docker, no network: runs everywhere in seconds
  MyApp.Tests.Integration/   // Docker required
  MyApp.Tests.E2E/           // Docker and browsers required
  MyApp.Tests.Support/       // shared fixtures: factory, database fixture, builders (the kit of this skill)
```

- A modular monolith keeps the same levels per module and layer instead (`tests/Modules/<Module>/<Module>.Domain.UnitTests`,
  `...Infrastructure.IntegrationTests`, `...Presentation.FunctionalTests`, with the support project in `tests/Testing`):
  see `dotnet-clean-architecture`. The rules below apply to both layouts.
- Split by **what each level needs to run**, so a developer without Docker can still run unit tests
  and CI can run levels in parallel stages.
- Mirror the production namespace inside each project (`MyApp.Tests.Unit.Orders`); one test class
  per behavior area, not necessarily per production class.
- The support project references xUnit's extensibility package (`xunit.v3.extensibility.core`), not
  the full test framework, and is not itself a test project.

## Time budgets

Budgets keep the suite usable; when a level exceeds its budget, remove duplicates before adding hardware.

| Level | Budget | When exceeded |
|---|---|---|
| Unit | Under 30 seconds for the whole project | Look for hidden I/O, sleeps or heavy setup |
| Integration | A few minutes | Share containers per collection, reset data with Respawn instead of recreating databases, remove tests that repeat unit-level rules |
| E2E | Under 10 minutes | Fewer journeys; move rule checks down to integration or unit |

## CI stages

| Stage | Runs | Blocks |
|---|---|---|
| Every push / pull request | Build with analyzers, unit tests, integration tests (Docker available on the agent), audit script | Merge |
| After merge to the main branch | E2E tests against the application with its real database | Release |
| After deployment | Smoke tests against the environment | Promotion to the next environment / rollback |
| Scheduled (nightly or weekly) | Mutation testing of critical modules, dependency and license checks | Nothing; produces a report to act on |

## Starting with an untested codebase

1. Do not chase coverage across the whole codebase.
2. Add a test with every bug fix and every change, at the lowest level that reproduces it.
3. Before refactoring risky legacy code, write **characterization tests**: integration tests that
   record what the code does today (status codes, stored rows, responses), then refactor.
4. Add the cross-cutting safety nets once: every endpoint has authorization, the host builds with
   `ValidateOnBuild`, all migrations apply to an empty database.
5. Add E2E tests for the two or three journeys that would stop the business.
