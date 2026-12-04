# Sources and verification

Consulted in December 2026.

## Contents
- [Practical verification (SDK 10.0.404)](#practical-verification-sdk-100404)
- [Measurement: exceptions versus Result](#measurement-exceptions-versus-result)
- [Official .NET and C# documentation](#official-net-and-c-documentation)
- [ASP.NET Core and HTTP](#aspnet-core-and-http)
- [Libraries and community](#libraries-and-community)
- [Not verified locally](#not-verified-locally)

## Practical verification (SDK 10.0.404)

Environment: .NET SDK 10.0.404, runtime 10.0.15, C# 14, macOS arm64.

- All of `assets/code` compiles with `Nullable=enable`, `TreatWarningsAsErrors=true` and
  `AnalysisLevel=latest-recommended`, also when installed with `install-result-pattern.sh` in a
  different namespace.
- **46 integration checks** in an ASP.NET Core 10 API with `TestServer`, EF Core 10.0.15 (SQLite
  at run time as a verification aid of this skill, not a test strategy (`dotnet-testing`); SQL Server and Npgsql 10.0.4
  compiled): `default` semantics, conversions,
  `TryGetValue`, `Bind`/`Map`/`Ensure`/`Match`/`MapError`/`Tap`, LINQ, `Task<Result<T>>` chains,
  `Combine`, equality, domain factories, 201/400/404/409/422/500 with Problem Details, `traceId`,
  MVC controller, unique index → 409, optimistic concurrency → 409, HTTP client
  (200/404/503/network error) and an unexpected exception without leaking details.
- **8 xunit.v3 4.0.3 tests** from the examples in [testing.md](testing.md) (domain, assertions,
  HTTP translation without a server, handler with a duplicate, validation decorator, transaction
  with rollback/commit).
- OpenAPI document generated with `Microsoft.AspNetCore.OpenApi` 10.0.15: responses 201/400 and
  404/409 with `ProducesProblem`; 400 as `HttpValidationProblemDetails`.
- Compiler edge cases: CS0029 when converting from an interface-typed expression, CS0457 with
  `Result<Error>`, a valid conversion from a concrete class to `Result<IReadOnlyList<T>>`.
- CA1806 with `additional_use_results_methods` (simple name, several with `|`, documentation ID).
- `Results<...>` arity: from 2 to 6 types in `Microsoft.AspNetCore.Http.Results.dll` 10.0.15.
- `ExceptionHandlerOptions.SuppressDiagnosticsCallback` present in ASP.NET Core 10.0.15.
- `scripts/audit-results.sh`: the 8 rules detected in a test file, with no false positives on its
  valid lines.
- `net10.0` compatibility of every package cited (`.nuspec` targets) and pinned 10.x versions
  for the Microsoft packages; the closed `record` hierarchy compiled on `net10.0`.
- Licenses checked in the nuget.org API (`.nuspec` of the exact version) and, when the package
  does not declare one, in the repository.

The code blocks in the references omit some `using` directives. Besides the implicit ones of the
web SDK they use: `System.Diagnostics.CodeAnalysis`, `System.Net`, `System.Net.Http.Json`,
`System.Text.Json`, `Microsoft.AspNetCore.Diagnostics`, `Microsoft.AspNetCore.Http.HttpResults`,
`Microsoft.AspNetCore.Mvc`, `Microsoft.AspNetCore.Mvc.ModelBinding`,
`Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Storage`,
`Microsoft.Data.SqlClient`, `Npgsql`.

## Measurement: exceptions versus Result

BenchmarkDotNet 0.15.8, .NET 10.0.15, Apple M1 Pro, `DefaultJob`. Code in
`assets/benchmarks/FailureCostBenchmark.cs`.

| Method | Mean | Allocated |
|---|---:|---:|
| Exception thrown and caught (1 level) | 3,366 ns | 320 B |
| Exception thrown and caught (5 levels) | 4,417 ns | 784 B |
| Failed Result (1 level) | 4.6 ns | 32 B |
| Failed Result propagated 5 levels copying errors | 42.6 ns | 160 B |
| Plain value (success, baseline) | 0.48 ns | 0 B |
| Successful Result propagated 5 levels | 10.3 ns | 0 B |

Reading: on this machine a failure with Result is ~700 times cheaper than an exception, and the
success path does not allocate. With `Bind`/`Map` the propagation shares the error array (without
the per-level copy of the 5-level case). Absolute values change with the hardware; run it on
yours before quoting figures.

## Official .NET and C# documentation

- [Best practices for exceptions](https://learn.microsoft.com/en-us/dotnet/standard/exceptions/best-practices-for-exceptions)
- [Framework Design Guidelines — Exceptions and performance (Tester-Doer, Try-Parse)](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/exceptions-and-performance)
- [What's new in C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14) and the [extension members tutorial](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/tutorials/extension-members)
- [Nullable analysis attributes (`MaybeNullWhen`, `NotNullWhen`)](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/attributes/nullable-analysis)
- [What's new in .NET 10](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/overview)
- [Performance Improvements in .NET 9](https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-9/) (exception handling ~2× faster) and [in .NET 10](https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-10/)
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
- [CA1806: Do not ignore method results](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1806)
- [LoggerMessage source generation](https://learn.microsoft.com/en-us/dotnet/core/extensions/logger-message-generator)

## ASP.NET Core and HTTP

- [Handle errors in ASP.NET Core APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0) — `IExceptionHandler`, `IProblemDetailsService`, `TypedResults` for expected errors.
- [Create responses in Minimal API applications](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses?view=aspnetcore-10.0) — `TypedResults` and `Results<T1, ..., TN>`.
- [What's new in ASP.NET Core in .NET 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0) — Minimal API validation, exception handler changes.
- [RFC 9457 — Problem Details for HTTP APIs](https://www.rfc-editor.org/rfc/rfc9457)
- [RFC 9110 — HTTP Semantics (status codes)](https://www.rfc-editor.org/rfc/rfc9110)
- [Microsoft.Extensions.Http.Resilience](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience) (MIT)
- [xUnit1051](https://xunit.net/xunit.analyzers/rules/xUnit1051) and [dotnet test with Microsoft.Testing.Platform](https://aka.ms/dotnet-test-mtp-error)

## Libraries and community

- Scott Wlaschin, [Railway Oriented Programming](https://fsharpforfunandprofit.com/rop/) — the origin of the "two rails" model.
- [SSW Rules — Do you use the Result pattern?](https://www.ssw.com.au/rules/do-you-use-the-result-pattern) — a community comparison of libraries.
- Repositories: [ErrorOr](https://github.com/amantinband/error-or), [FluentResults](https://github.com/altmann/FluentResults), [Ardalis.Result](https://github.com/ardalis/Result), [CSharpFunctionalExtensions](https://github.com/vkhorikov/CSharpFunctionalExtensions), [OneOf](https://github.com/mcintyre321/OneOf), [Dunet](https://github.com/domn1995/dunet), [EntityFramework.Exceptions](https://github.com/Giorgi/EntityFramework.Exceptions).
- Licenses (nuget.org, exact version): ErrorOr 2.1.1 MIT (repository), FluentResults 4.0.0 MIT,
  Ardalis.Result 10.1.0 MIT, CSharpFunctionalExtensions 3.7.0 MIT, OneOf 3.0.271 MIT,
  Dunet 1.16.2 MIT, DotNext 6.15.0 MIT, LanguageExt.Core 4.4.9 MIT,
  EntityFrameworkCore.Exceptions 10.0.2 Apache-2.0 (dependency DbExceptionClassifier 1.0.2 Apache-2.0), xunit.v3 4.0.3 Apache-2.0,
  Shouldly 4.3.0 BSD-3-Clause, AwesomeAssertions 9.6.0 Apache-2.0, Testcontainers 4.17.0 MIT,
  JetBrains.Annotations MIT. **Excluded because of a commercial license**: FluentAssertions 8.x,
  MediatR 13+ and AutoMapper 15+ (their own license file instead of a permissive license).

## Not verified locally

- Run-time translation of SQL Server (2601, 2627, 547) and PostgreSQL (23505, 23503) error codes:
  compiled against the providers, but no servers were available; the equivalent logic ran with SQLite.
- The `WebApplicationFactory<Program>` test in [testing.md](testing.md) is based on the documented
  pattern; the equivalent HTTP paths ran with `TestServer`.
