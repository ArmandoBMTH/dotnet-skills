# Running tests

## Contents
- [Microsoft.Testing.Platform in .NET 10](#microsofttestingplatform-in-net-10)
- [Commands](#commands)
- [Parallelism and configuration](#parallelism-and-configuration)
- [Selecting tests in CI](#selecting-tests-in-ci)
- [CI pipeline](#ci-pipeline)

## Microsoft.Testing.Platform in .NET 10

- xUnit v3 test projects are executables. Since xUnit v3 4.0 (August 2026) the `xunit.v3` package
  includes Microsoft.Testing.Platform (MTP) v2 by default; MTP v1 is no longer supported.
- The .NET 10 SDK runs MTP natively in `dotnet test` when the solution opts in with `global.json`:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

- With that setting, every test project of the solution must use MTP; mixing VSTest projects is an
  error. Without it, the .NET 10 SDK runs `dotnet test` in VSTest mode, which MTP v2 no longer
  supports ("Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on
  .NET 10 SDK and later").
- `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` are only needed for tools that still use
  VSTest; to stay on VSTest deliberately, reference `xunit.v3.mtp-off` instead of `xunit.v3`.

## Commands

```bash
dotnet test                                              # every test project of the solution
dotnet test --project tests/MyApp.Tests.Unit             # one project
dotnet test --project tests/MyApp.Tests.Integration --filter-class "MyApp.Tests.Integration.OrdersApiTests"
dotnet test --project tests/MyApp.Tests.Unit --filter-method "*Discount*"
dotnet test --project tests/MyApp.Tests.Unit --filter-trait "Category=Slow"
dotnet test --minimum-expected-tests 100                 # fails (exit code 9) if fewer tests ran; zero tests also fails (exit code 8)
dotnet run --project tests/MyApp.Tests.Unit              # the test executable directly
```

These commands were run with SDK 10.0.404 and xUnit v3 4.0.3 on the sample of `assets/tests`.

## Parallelism and configuration

- Default: test collections (one per class unless `[Collection]` groups them) run in parallel;
  tests in a collection run one after another.
- xUnit v3 4.0 adds `parallelMode`: `collections` (the default), `none`, or `all` (every test in
  parallel, with opt-outs per collection, class or method); use `all` only for suites with no shared state.
- With MTP, settings go in `testconfig.json` at the root of the test project (`xunit.runner.json` for
  other runners):

```json
{
  "$schema": "https://xunit.net/schema/current/xunit.testconfig.schema.json",
  "xUnit": {
    "culture": "invariant",
    "parallelMode": "collections",
    "maxParallelThreads": "default"
  }
}
```

- A fixed culture makes number and date formatting identical on every machine.

- Long-running integration and E2E tests: give the whole run a timeout in CI rather than per-test
  timeouts that hide slow tests.

## Selecting tests in CI

| Need | Mechanism |
|---|---|
| Run levels in separate stages | Separate projects (`Tests.Unit`, `Tests.Integration`, `Tests.E2E`) |
| Exclude quarantined flaky tests | `[Trait("Category", "Quarantine")]` and a filter in CI, with an issue per test |
| Run a slow subset nightly | A trait, never a separate copy of the tests |

## CI pipeline

GitHub Actions example (Ubuntu agents include Docker, so Testcontainers works without setup):

```yaml
jobs:
  test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x
      - run: dotnet build --configuration Release
      - run: dotnet test --project tests/MyApp.Tests.Unit --configuration Release --no-build
      - run: dotnet test --project tests/MyApp.Tests.Integration --configuration Release --no-build
      - run: bash .claude/skills/dotnet-testing/scripts/audit-tests.sh tests --strict

  e2e:
    needs: test
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x
      - run: dotnet build tests/MyApp.Tests.E2E --configuration Release
      - run: pwsh tests/MyApp.Tests.E2E/bin/Release/net10.0/playwright.ps1 install --with-deps chromium
      - run: dotnet test --project tests/MyApp.Tests.E2E --configuration Release --no-build
      - uses: actions/upload-artifact@v4
        if: failure()
        with:
          name: playwright-traces
          path: tests/MyApp.Tests.E2E/bin/Release/net10.0/playwright-traces
```

- Pin action versions to the ones your organization approves; the versions above are examples.
- Cache NuGet packages and Docker images where the CI system allows it; pull images once per job.
