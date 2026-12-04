# What is worth testing

A test is an investment with a running cost: it takes time to write, time on every build and time
every time the code it touches changes. It pays back only when it catches a regression that would
otherwise reach users, or lets someone change code without fear. This reference gives the criteria
to decide, before writing a test, whether it will pay back.

## Contents
- [The four questions](#the-four-questions)
- [Ranking by risk](#ranking-by-risk)
- [Worth a test](#worth-a-test)
- [Never worth a test](#never-worth-a-test)
- [Gray areas](#gray-areas)
- [How many cases](#how-many-cases)
- [When to delete a test](#when-to-delete-a-test)
- [Examples: low-value tests and what to do instead](#examples-low-value-tests-and-what-to-do-instead)

## The four questions

Write the test only when every answer is yes.

| Question | Yes when | No when |
|---|---|---|
| **Breakable?** Could a realistic change break this behavior? | There are branches, boundaries, combinations, conversions, a contract with a component you do not control, or concurrency | The code has no decision in it (assignments, delegation, auto-properties) or the compiler would reject the mistake |
| **Matters?** Would anyone notice if it broke? | Users see it, data or money is affected, security depends on it, another system depends on it | It is an internal detail with no observable effect |
| **Not already proven?** | No other test, type, analyzer or framework guarantee covers the same failure | A unit test already covers the rule, the compiler enforces it, or the framework is the one doing the work |
| **Survives refactoring?** | It checks an outcome through a public surface: a return value, a response, stored state, a message sent | It checks how the code works: private methods, call order, which collaborator was called with which arguments |

The fourth question is the one most suites fail: tests coupled to the implementation fail on every
refactor without any bug, so people stop trusting them and start updating them mechanically.

## Ranking by risk

When time is limited, test in order of **impact × likelihood**:

| | Likely to break (complex, changing often, many inputs) | Unlikely to break (simple, stable) |
|---|---|---|
| **High impact** (money, data loss, security, legal, core journey) | Thorough: every boundary, failure path, concurrency, plus one E2E journey | A few focused tests of the outcome |
| **Low impact** (cosmetic, internal tools, easy to fix) | A few tests of the main rules | No dedicated tests: covered indirectly or not at all |

Signals of likelihood: cyclomatic complexity, change frequency in version control, number of
past bugs in the area, number of input combinations, time zones, concurrency, parsing of external
data, and integrations with other teams' services.

## Worth a test

| Behavior | Why | Typical level |
|---|---|---|
| Business rules with conditions and limits | Most regressions come from boundary and combination mistakes | Unit, with a case at, below and above each limit |
| Calculations (money, rounding, discounts, units) | Small mistakes are expensive and silent | Unit, with known reference values |
| Dates and times (expirations, schedules, time zones, daylight saving) | Bugs appear only at certain instants | Unit with an explicit `now` or `FakeTimeProvider` |
| State transitions and permissions (who may do what, when) | Security and data integrity | Unit for the rule; one integration test per policy |
| Parsing, normalization and validation of external input | Input comes in unexpected shapes | Unit (validators), one integration test for the HTTP response |
| Queries with filters, paging and sorting | SQL translation and data shape are only real on the real engine | Integration with the database |
| Unique constraints, concurrency tokens, transactions | Only the database guarantees them | Integration with the database, including a concurrent case |
| Migrations | A migration that fails stops the deployment | Integration: apply all migrations to an empty database |
| The HTTP contract (status codes, problem details, public JSON shape) | Clients depend on it | Integration with `WebApplicationFactory` |
| Authorization of each endpoint | One forgotten attribute exposes data | One test that checks every endpoint has a policy, plus one per policy |
| Calls to other services | Their failures (404, timeouts, 5xx) need handling | Integration with a stubbed handler |
| Background work (consumers, outbox, schedulers) | Runs without a user watching | Integration with `Eventually` or a fake clock |
| Critical user journeys (sign up, checkout, the main task of the app) | The business stops if they break | One E2E test each |
| A bug that reached production | It already happened once | The lowest level that reproduces it |
| DI composition (`ValidateOnBuild`, `ValidateScopes`) | A missing registration fails at runtime | One integration test that builds the host |

## Never worth a test

| Code | Why not | What covers it instead |
|---|---|---|
| Auto-properties, getters and setters, `init` accessors | No decision to break | The compiler |
| Record, DTO and entity constructors without logic | Same | The compiler; serialization is covered by API tests |
| One-to-one mapping between layers | A test restates the mapping line by line | One API or repository round trip; or a source-generated mapper |
| Constants, enum values, configuration classes | A test duplicates the value | Code review |
| Generated code (EF migrations' designer files, source generators' output) | Not yours | The generator's tests; applying migrations |
| Framework features (routing matches, `[Required]` rejects null, EF tracks changes, DI resolves) | Microsoft tests them | Your integration tests exercise them in passing |
| Private methods | They are implementation | The public method that uses them |
| Pure delegation (`controller → handler → repository` without logic) | Nothing can go wrong that another test does not catch | The integration test of the endpoint |
| Log statements and their text | Logs are not behavior unless they are a requirement | Assert only audit or security logs that are specified |
| Interactions between your own classes (`Received(1).SaveAsync()`) | Coupled to the implementation | Assert the outcome: what is stored, returned or sent |
| Third-party libraries and the .NET runtime | Not yours to fix | Their maintainers; pin versions |
| Constructor null guards (`ArgumentNullException.ThrowIfNull`) in application code | Nullable reference types and DI already prevent nulls | The compiler; test them only in public libraries |
| Exception and error message texts | Copy changes without behavior changing | Assert the error code or type |
| UI layout details (pixels, colors, CSS) | Change constantly, rarely break behavior | Visual review; a screenshot comparison only for a design system |

## Gray areas

| Case | Test it when | Skip it when |
|---|---|---|
| Mapping with logic (formatting, defaults, conditional fields) | The logic has branches or clients depend on the output | It is a straight copy |
| Simple CRUD endpoints | Once per resource: create, read back, the main failure (404/409) and authorization | Every field and every validation rule again |
| Validators (FluentValidation) | Custom rules, cross-field rules, boundaries | `NotEmpty()`/`MaximumLength()` already declared; one test proves the validator is wired |
| Extension methods and helpers | They have branches or are shared widely | They wrap one framework call |
| Snapshot tests (Verify) | A public contract that must not change unnoticed (OpenAPI document, public event schema) | Internal objects: snapshots get approved without reading |
| Performance | A known hot path with a budget (use BenchmarkDotNet, not unit tests) | Everything else |
| Constructor null guards in a **public NuGet library** | Callers may not use nullable annotations | Application code |

## How many cases

- **Boundaries**: for each limit, the value at the limit and the first value beyond it. A value in the
  middle adds nothing once both boundaries are covered.
- **Equivalence classes**: one representative per class of input that the code treats the same way.
- **Combinations**: only when the rule combines conditions; use `[Theory]` rows, not copies of the test.
- **Failure paths**: one test per distinct outcome (each error code), not per input that produces it.
- **Stop** when a new case would not fail for any plausible bug that the existing cases miss.

## When to delete a test

Delete (or rewrite) a test when any of these is true:

- It never failed for a real bug and breaks on every refactor (it tests the implementation).
- Another test fails for exactly the same reasons (duplicate coverage at a higher, slower level).
- It is flaky and nobody fixed it within a week of quarantine.
- It is skipped without an issue, or commented out.
- It asserts nothing meaningful (`Assert.NotNull` on a value that is never null, no assertion at all).
- The behavior it protects no longer exists or no longer matters.
- Breaking the code it covers does not make it fail (mutation testing reports it as useless).

Deleting a low-value test is an improvement, not a loss: the suite gets faster and every remaining
failure means something.

## Examples: low-value tests and what to do instead

```csharp
// ❌ Tests the compiler: no decision to break.
[Fact]
public void Constructor_SetsProperties()
{
    var customer = new Customer("Ada", "ada@example.com");
    Assert.Equal("Ada", customer.Name);
    Assert.Equal("ada@example.com", customer.Email);
}
// ✅ Nothing: the API round trip test (create, then read back) already proves the data flows.
```

```csharp
// ❌ Restates the implementation; breaks if the handler batches saves, passes after a bug in the rule.
[Fact]
public async Task Handle_CallsRepositoryOnce()
{
    await handler.HandleAsync(command, CancellationToken.None);
    await repository.Received(1).AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
}
// ✅ Assert the outcome against a fake or the real database: the order exists with the right total.
```

```csharp
// ❌ Retests the framework: [Required] has been tested by Microsoft.
[Fact]
public async Task Post_MissingName_Returns400() { /* ... */ }
// ✅ One test proves that validation errors become a 400 problem with field errors; the custom rules
//    (cross-field, boundaries) are unit tests of the validator.
```

```csharp
// ❌ The same rule at three levels: unit, API and browser.
// ✅ Boundaries in unit tests; one API test that proves the rule is wired; the journey once in E2E.
```

```csharp
// ❌ Mocked DbContext: passes while the real query fails to translate or violates a constraint.
var db = Substitute.For<AppDbContext>();
// ✅ Integration test against PostgreSQL or SQL Server in Docker (Testcontainers), reset with Respawn.
```
