# Testing problem responses

## What to assert

| Test | Assertions |
|---|---|
| Every error path of an endpoint | Status code, `Content-Type: application/problem+json`, `type`, `errorCodes` |
| Unhandled exception | 500, no exception text in the body, `traceId` present, exception logged once |
| Validation | 400, `errors` keys are the JSON paths and `errorCodes` (FluentValidation filter, `Result`); CLR-name keys and no `errorCodes` for the built-in validation |
| Unknown route, wrong method | 404 / 405 problem, `Allow` on 405 |
| Rate limit | 429, `Retry-After`, problem type |
| Catalog | Registered code → its type and title; same code with another status → default type |
| Client reader | Valid problem, wrong member types ignored, relative type resolved, non-problem media type, oversize and malformed bodies |

Assert `type` and `errorCodes`, not `title` or `detail` texts (they can be localized).

## In-memory pipeline

```csharp
[Fact]
public async Task Get_UnhandledException_Returns500WithoutTheExceptionContent()
{
    await using WebApplication app = await StartAsync();

    HttpResponseMessage response = await app.GetTestClient().GetAsync("/boom", TestContext.Current.CancellationToken);
    string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    Assert.DoesNotContain("connection string", body, StringComparison.OrdinalIgnoreCase);
}
```

- Build the application with `WebApplication.CreateSlimBuilder()` and `UseTestServer()`, or with
  `WebApplicationFactory<TProgram>` (`Microsoft.AspNetCore.Mvc.Testing`) for the real `Program`.
- The test project in `assets/tests` uses `Microsoft.NET.Sdk` with
  `<FrameworkReference Include="Microsoft.AspNetCore.App" />`; under `Microsoft.NET.Sdk.Web` its
  explicit `using` directives are redundant (IDE0005) and can be removed.
- With the .NET 10 SDK, `dotnet test` runs xUnit v3 projects through Microsoft.Testing.Platform only
  when `global.json` opts in: `{ "test": { "runner": "Microsoft.Testing.Platform" } }`; without it,
  run the test project with `dotnet run`.
- Run the tests in the **Production** environment for leakage checks.
- Capture logs with `FakeLogCollector` (`Microsoft.Extensions.Diagnostics.Testing`, MIT) to prove
  that unexpected exceptions are logged exactly once (the .NET 10 handled-exception change).

The full examples are in `assets/tests`: `ProblemDetailsPipelineTests`, `ProblemTypeCatalogTests`
and `ProblemResponseReaderTests`.
