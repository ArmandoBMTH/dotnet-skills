# End-to-end tests

End-to-end (E2E) tests drive the application as a user does, through a real browser, against the
whole system. They are the only tests that prove the page, its JavaScript, the API, authentication
and the database work together, and the slowest and most fragile ones. Keep **few**, chosen on purpose.

## Contents
- [Choosing the journeys](#choosing-the-journeys)
- [Playwright for .NET](#playwright-for-net)
- [Where the application runs](#where-the-application-runs)
- [Writing stable tests](#writing-stable-tests)
- [Authentication](#authentication)
- [Diagnosing failures](#diagnosing-failures)
- [Smoke tests after deployment](#smoke-tests-after-deployment)
- [Applications without a browser UI](#applications-without-a-browser-ui)
- [Component tests for Blazor](#component-tests-for-blazor)

## Choosing the journeys

A journey deserves an E2E test when **all** of these hold:

- It is a path real users take to get value (sign up, sign in, search and buy, submit the main form,
  pay, the core task of the application).
- If it broke, the business would stop or users would leave, and you would want to know before them.
- It crosses layers that no single integration test exercises together (page + script + API + data).

Typical count: **3 to 10 per application**. Each test follows one journey with its main success
path and, at most, the failure a user meets most often. Everything else stays below:

| Check | Level |
|---|---|
| Every validation message, every boundary | Unit (validators, domain) |
| Every status code and error format | Integration (HTTP) |
| Every permission combination | Integration (authorization policies) |
| Layout, colors, copy | Review, or visual comparison only for a design system |

## Playwright for .NET

Playwright (MIT) drives Chromium, Firefox and WebKit with auto-waiting and web-first assertions.

```xml
<PackageReference Include="xunit.v3" Version="4.0.3" />
<PackageReference Include="Microsoft.Playwright.Xunit.v3" Version="1.65.2" />
<!-- Overrides the transitive 17.3.0 (proprietary Microsoft .NET library license) with the MIT-licensed line. -->
<PackageReference Include="Microsoft.TestPlatform.ObjectModel" Version="18.12.0" />
```

```bash
dotnet build tests/MyApp.Tests.E2E
pwsh tests/MyApp.Tests.E2E/bin/Debug/net10.0/playwright.ps1 install --with-deps chromium
```

Test classes derive from `PageTest` (a fresh browser context and page per test, so tests are isolated):

```csharp
public sealed class BookingJourneyTests(BookingsAppFixture app) : PageTest, IClassFixture<BookingsAppFixture>
{
    public override BrowserNewContextOptions ContextOptions() => new()
    {
        BaseURL = app.BaseAddress.ToString(),
        ExtraHTTPHeaders = TestAuthentication.HeadersFor(TestUser.Create("alice")),
    };

    [Fact]
    public async Task BookingASlot_ShowsTheConfirmation_AndTheSameSlotCannotBeBookedAgain()
    {
        await Page.GotoAsync("/");
        await Page.GetByLabel("Room").FillAsync(roomId);
        await Page.GetByLabel("Slot start (UTC)").FillAsync("2030-01-07T10:00");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Book" }).ClickAsync();

        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Booked for");
    }
}
```

The browser and headed mode come from environment variables, not from code: `BROWSER=firefox`,
`HEADED=1`, and `PWDEBUG=1` to step through a test with the Playwright Inspector.

## Where the application runs

| Option | How | Use |
|---|---|---|
| In the test process, on a real port | .NET 10 `WebApplicationFactory.UseKestrel(0)` + `StartServer()`, with the database in Docker | Pull requests and main branch: fast, isolated, stubs for third parties, fake clock available |
| A deployed test environment | `BaseURL` from configuration (`E2E_BASE_URL`) | Before promoting a release; real configuration and infrastructure |
| Production | Read-only smoke tests | After deployment ([Smoke tests](#smoke-tests-after-deployment)) |

`BookingsAppFixture` in `assets/tests/E2E` starts PostgreSQL, the application on a free Kestrel port
and reads the address from `IServerAddressesFeature`. `TestServer` (the default of the factory)
cannot be reached by a browser; `UseKestrel` must be called before the server starts.

## Writing stable tests

| Do | Do not |
|---|---|
| Locate by role and accessible name: `GetByRole(AriaRole.Button, new() { Name = "Book" })`, `GetByLabel("Room")` | CSS or XPath tied to layout (`div > div:nth-child(3)`) |
| `data-testid` only when no accessible name exists | Text that changes with translations, when a role is available |
| Web-first assertions that wait: `Expect(locator).ToHaveTextAsync(...)` | `Assert.Equal(await locator.TextContentAsync(), ...)` without waiting |
| Let actions auto-wait for the element to be actionable | `WaitForTimeoutAsync`, `Thread.Sleep` |
| Create the data a test needs through the API or the database | Depend on data left by another test or created by hand |
| One journey per test, independent of the others | A long chain of tests that must run in order |

Locating by role also checks that the page is accessible: a button without a name fails the test.

## Authentication

- In-process runs: `TestAuthHandler` and `ExtraHTTPHeaders` (as above): real authorization, no login
  page in every test.
- Deployed environments: log in **once** per run through the real login page with a dedicated test
  account, save the session with `Context.StorageStateAsync(new() { Path = "auth.json" })` and load it
  in `ContextOptions()` (`StorageStatePath`). Credentials come from the CI secret store, never from
  the repository.
- One E2E test of the login page itself is enough.

## Diagnosing failures

- Record a trace for every test and keep it only when the test fails; publish the folder as a CI
  artifact and open a trace with `pwsh playwright.ps1 show-trace <file>` (actions, DOM snapshots,
  network, console):

```csharp
public override async ValueTask InitializeAsync()
{
    await base.InitializeAsync();
    await Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true });
}

public override async ValueTask DisposeAsync()
{
    bool failed = TestContext.Current.TestState?.Result == TestResult.Failed;
    string? path = failed
        ? Path.Combine(AppContext.BaseDirectory, "playwright-traces", $"{TestContext.Current.Test?.UniqueID}.zip")
        : null;
    await Context.Tracing.StopAsync(new() { Path = path }); // no path: the trace is discarded
    await base.DisposeAsync();
}
```

- Screenshots and video are optional; the trace usually contains what is needed.
- A failure that does not reproduce locally is a flaky test: quarantine it and find the race
  (missing web-first assertion, shared data, animation) instead of adding retries.

## Smoke tests after deployment

Two to five quick, read-only checks against the deployed environment:

- The health endpoint answers and reports its dependencies healthy.
- The home page loads and the user can sign in with the smoke-test account.
- One read of the most important data works.

They catch configuration, secret, certificate and network problems that no earlier test can see.
They never create real orders, payments or messages.

## Applications without a browser UI

- **HTTP APIs**: the "E2E" level is a few journeys through the API against a deployed environment
  (create → read → act → verify), written with `HttpClient`; most API behavior stays in
  integration tests with `WebApplicationFactory`.
- **Workers and consumers**: publish a message to the real broker in a test environment and wait
  (`Eventually`) for the observable effect.
- **Desktop and mobile apps (MVVM)**: test view models with unit tests; UI automation (Appium,
  Apache-2.0) only for the few critical flows, because device tests are the slowest of all.

## Component tests for Blazor

bUnit (MIT) renders Razor components in memory, in milliseconds, without a browser. Use it for
components with logic (conditional rendering, form validation, event callbacks); leave journeys to
Playwright and do not test markup that has no logic.

```csharp
using BunitContext context = new();
IRenderedComponent<Counter> counter = context.Render<Counter>();
counter.Find("button").Click();
counter.Find("p").MarkupMatches("<p>Current count: 1</p>");
```
