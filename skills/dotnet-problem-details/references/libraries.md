# Libraries

Problem Details need **no third-party package** on .NET 10: everything is part of ASP.NET Core
(MIT). Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial
software (MIT, Apache-2.0, BSD or another license in the permissive allow-list of the
`csharp-design-patterns` skill), checked per exact version with its `check-licenses.sh` script.
`Microsoft.*` and `System.*` packages stay on their 10.x line.

## Built into ASP.NET Core 10

| API | Use |
|---|---|
| `AddProblemDetails`, `ProblemDetailsOptions.CustomizeProblemDetails`, `IProblemDetailsService`, `IProblemDetailsWriter` | Writing every problem |
| `UseExceptionHandler`, `IExceptionHandler`, `ExceptionHandlerOptions` (`StatusCodeSelector`, `SuppressDiagnosticsCallback`) | Exceptions |
| `UseStatusCodePages` | Responses without a body |
| `TypedResults.Problem`, `TypedResults.ValidationProblem`, `ProblemHttpResult`, `ValidationProblem` | Minimal APIs |
| `ProblemDetails`, `ValidationProblemDetails`, `ProblemDetailsFactory`, `ApiBehaviorOptions` | MVC |
| `Microsoft.AspNetCore.OpenApi` 10.x | OpenAPI documents |

## Packages used by the assets and tests

| Package | Version | License | Use |
|---|---|---|---|
| `Microsoft.AspNetCore.TestHost` | 10.0.15 | MIT | In-memory pipeline tests |
| `Microsoft.Extensions.Diagnostics.Testing` | 10.11.1 | MIT | `FakeLogCollector` to assert logging |
| `xunit.v3` | 4.0.3 | Apache-2.0 | Tests |

## Discouraged

| Package | Status | Reason | Instead |
|---|---|---|---|
| `Hellang.Middleware.ProblemDetails` 6.5.1 | ⚠️ Discouraged | MIT, but its last release (August 2022) targets up to `net6.0`; ASP.NET Core has had the same features built in since .NET 7 | `AddProblemDetails` + `IExceptionHandler` |
| Hand-written error envelopes (`{ "error": ... }`) | ❌ | Not a standard; clients and tooling cannot treat errors uniformly | Problem details |
