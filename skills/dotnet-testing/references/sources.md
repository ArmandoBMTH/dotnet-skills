# Sources

Documentation and articles consulted (December 2026), plus the behavior verified by running the
sample tests with the .NET 10 SDK (10.0.404), xUnit v3 4.0.3 and Microsoft.Testing.Platform.

## Strategy and value of tests

- [Unit testing best practices for .NET](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices).
- [Martin Fowler: The Practical Test Pyramid](https://martinfowler.com/articles/practical-test-pyramid.html) and [Test Coverage](https://martinfowler.com/bliki/TestCoverage.html).
- [Kent C. Dodds: The Testing Trophy and Testing Classifications](https://kentcdodds.com/blog/the-testing-trophy-and-testing-classifications).
- [Spotify Engineering: Testing of Microservices (honeycomb)](https://engineering.atspotify.com/2018/01/testing-of-microservices).
- [Google Testing Blog: Test Flakiness](https://testing.googleblog.com/2016/05/flaky-tests-at-google-and-how-we.html).
- [Mutation testing in .NET](https://learn.microsoft.com/en-us/dotnet/core/testing/mutation-testing).

## Frameworks and running

- [xUnit.net v3 4.0.0 release notes](https://xunit.net/releases/v3/4.0.0), [Microsoft Testing Platform support](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform), [testconfig.json](https://xunit.net/docs/config-testconfig-json).
- [Testing with dotnet test (MTP mode, global.json)](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-with-dotnet-test), [dotnet test with MTP](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-mtp).
- [coverlet with Microsoft.Testing.Platform](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/Coverlet.MTP.Integration.md).
- [Stryker.NET configuration](https://github.com/stryker-mutator/stryker-net/blob/master/docs/configuration.md) and [releases](https://github.com/stryker-mutator/stryker-net/releases).

## Integration

- [Integration tests in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-10.0), [WebApplicationFactory API (UseKestrel, StartServer)](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.mvc.testing.webapplicationfactory-1?view=aspnetcore-10.0).
- [What's new in ASP.NET Core 10 (public Program class generator)](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0).
- [Choosing a testing strategy for EF Core](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy).
- [Testcontainers for .NET](https://dotnet.testcontainers.org/), [Respawn](https://github.com/jbogard/Respawn).
- [TimeProvider and FakeTimeProvider](https://learn.microsoft.com/en-us/dotnet/standard/datetime/timeprovider-overview).

## End-to-end

- [Playwright for .NET: test runners](https://playwright.dev/dotnet/docs/test-runners), [running and debugging tests](https://playwright.dev/dotnet/docs/running-tests), [trace viewer](https://playwright.dev/dotnet/docs/trace-viewer-intro), [locators](https://playwright.dev/dotnet/docs/locators), [best practices](https://playwright.dev/docs/best-practices).
- [bUnit](https://bunit.dev/docs/getting-started/writing-tests.html).

## Verified by running code

| Fact | Where it is used |
|---|---|
| `dotnet test` without the MTP opt-in in `global.json` fails with xUnit v3 4.x on the .NET 10 SDK ("Testing with VSTest target is no longer supported") | [running-tests.md](running-tests.md) |
| `--filter-method`, `--filter-class`, `--filter-trait`, `--minimum-expected-tests` (exit code 9) and zero tests (exit code 8) | [running-tests.md](running-tests.md#commands) |
| `testconfig.json` with `culture`, `parallelMode` and `maxParallelThreads` is accepted | [running-tests.md](running-tests.md#parallelism-and-configuration) |
| `coverlet.MTP` writes a Cobertura report with `--coverlet` | [test-quality.md](test-quality.md#coverage) |
| `UseSetting` values are visible to `Program.cs`, also before `Build()` | [integration-tests.md](integration-tests.md#configuration) |
| Replacing the primary handler through `ConfigureAll<HttpClientFactoryOptions>` in `ConfigureTestServices` also stubs a client that configures its own handler | [integration-tests.md](integration-tests.md#the-http-pipeline) |
| `ValidateScopes` makes a singleton that resolves a scoped `DbContext` fail the test | [integration-tests.md](integration-tests.md#the-http-pipeline) |
| Removing `RequireAuthorization()` fails the endpoint-enumeration test and the 401 test; removing the UTC conversion or widening the booking window fails the unit tests | [test-quality.md](test-quality.md#checking-a-single-test-by-breaking-the-code) |
| The 17 unit tests and the 4 Docker-free integration tests of `assets/tests` pass; the database and E2E tests compile (they need Docker, and Playwright browsers for E2E) | [SKILL.md](../SKILL.md) |
| `check-licenses.sh` (`csharp-design-patterns`) reports every package of the kit, sample and test projects as allowed once `Microsoft.TestPlatform.ObjectModel` 18.12.0 is referenced in the E2E project | [libraries.md](libraries.md) |
| Every class in `assets/code`, `assets/sample` and `assets/tests` builds with the analyzers of `csharp-coding-standards` and warnings as errors | [SKILL.md](../SKILL.md) |
