# Libraries for the Result pattern on .NET 10

## Contents
- [Scope: .NET 10 only](#scope-net-10-only)
- [Your own implementation or a library?](#your-own-implementation-or-a-library)
- [Library comparison (licenses and compatibility verified)](#library-comparison-licenses-and-compatibility-verified)
- [Notes per library](#notes-per-library)
- [Discriminated unions on .NET 10](#discriminated-unions-on-net-10)
- [Supporting packages with pinned versions for .NET 10](#supporting-packages-with-pinned-versions-for-net-10)

## Scope: .NET 10 only

Everything in this skill targets **.NET 10 (LTS, supported until November 14, 2028)** and **C# 14**:

- `<TargetFramework>net10.0</TargetFramework>`; do not move to a later framework or language
  version (the SDK 10 default `<LangVersion>`).
- Do not use features of later C# or .NET versions even if they appear in the current Microsoft
  documentation (marked "Added in .NET 11" / "C# 15").
- `Microsoft.*` and `System.*` packages are pinned to their **10.x** line. When you search NuGet,
  the latest version may be 11.x: do not install it in a `net10.0` project.

## Your own implementation or a library?

| Choose your own implementation (`assets/code`) if... | Choose a library if... |
|---|---|
| You want full control of the `Error` type and the HTTP mapping | The team already knows it and uses it in other services |
| You prefer zero dependencies in the domain | You need its ecosystem (generators, integrations) |
| It is ~300 lines the team can read and maintain | You do not want to maintain infrastructure code |

In both cases: **a single** Result representation across the whole solution.

Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial
software (MIT, Apache-2.0, BSD or another license in the permissive allow-list of the `csharp-design-patterns` skill). Check the license of the **exact version** before adding or
updating it with the `check-licenses.sh` script of the `csharp-design-patterns` skill.

## Library comparison (licenses and compatibility verified)

Data from the nuget.org API (`.nuspec` of the stated version) and from the repositories,
December 2026. "Targets" are the frameworks declared in the package; all of them can be used in a
`net10.0` project.

| Package | Version | License | Targets | Style | Several errors |
|---|---|---|---|---|---|
| `ErrorOr` | 2.1.1 | MIT (repository LICENSE; the .nuspec does not declare it) | **net10.0**, net8.0, netstandard2.0 | `ErrorOr<T>` with `Error` + `ErrorType`; implicit conversions | Yes |
| `FluentResults` | 4.0.0 | MIT | net9.0, net8.0, netstandard2.x | `Result<T>` (class) with hierarchical `IError`/`ISuccess` | Yes |
| `Ardalis.Result` (+ `.AspNetCore`) | 10.1.0 | MIT | net8.0, net7.0, net6.0, netstandard2.0 | `Result<T>` with statuses and translation to `ActionResult` | Yes (validation) |
| `CSharpFunctionalExtensions` | 3.7.0 | MIT | net8.0, net6.0, netstandard2.0 | `Result<T, E>`, `Maybe<T>`, functional operators | One per result |
| `OneOf` | 3.0.271 | MIT (licence.md) | netstandard2.0 and earlier | Discriminated unions `OneOf<T0, T1, ...>` | Depends on the design |
| `Dunet` | 1.16.2 | MIT | netstandard2.0 (generator) | Discriminated union generator | Depends on the design |
| `DotNext` | 6.15.0 | MIT | **net10.0** | `Result<T>` / `Result<T, TError>` as a struct, inside a larger library | One |
| `LanguageExt.Core` | 4.4.9 | MIT | netstandard2.0 | Full functional programming (`Fin<T>`, `Either`, `Validation`) | Yes (`Validation`) |

None has a commercial license in the stated versions. Check again when updating: several
popular .NET libraries switched to commercial licenses in major versions (FluentAssertions 8,
MediatR 13+, AutoMapper 15+).

## Notes per library

- **ErrorOr**: the closest to this skill's implementation (same `ErrorType` → HTTP concept) and it
  builds specifically for `net10.0`. A good default if you prefer a library.
- **FluentResults**: useful when errors form hierarchies with nested causes and success "reasons"
  are needed. `Result<T>` is a class (one allocation per result).
- **Ardalis.Result**: translates statuses into MVC/Minimal API responses with little code. Its
  latest release is from 2024 and declares up to `net8.0`; it works on .NET 10 but does not get
  recent improvements.
- **CSharpFunctionalExtensions**: a very complete functional API; a steeper learning curve; a
  single error per result (for accumulated validation use an error type with a list).
- **DotNext**: only `net10.0` in version 6.x; suitable if you already use other parts of DotNext.
- **LanguageExt**: only if the team adopts functional programming in general; overkill just for Result.

## Discriminated unions on .NET 10

C# 14 has no native discriminated unions. When an operation has a small, closed set of outcomes
with **different data** per case, .NET 10 offers three options:

| Option | When |
|---|---|
| `Result<T>` + `Error` (this skill) | Almost always: uniform errors, generic HTTP mapping, accumulated validation |
| Closed `record` hierarchy + `switch` | Few cases, no dependencies; the compiler does not guarantee exhaustiveness (add a `_` arm that throws `UnreachableException`) |
| `OneOf<T0, T1, ...>` or `Dunet` (MIT) | You need a checked exhaustive `Match` over heterogeneous cases |

```csharp
// Closed hierarchy with C# 14 (compiles on net10.0).
public abstract record CreateOrderOutcome
{
    // Nobody outside this type can add cases.
    private CreateOrderOutcome() { }

    public sealed record Created(Guid Id, string Number) : CreateOrderOutcome;
    public sealed record Duplicate(string Number) : CreateOrderOutcome;
}

string message = outcome switch
{
    CreateOrderOutcome.Created c => $"Created {c.Number}",
    CreateOrderOutcome.Duplicate d => $"Duplicate {d.Number}",
    _ => throw new UnreachableException(),
};
```

A common combination: `Result<T>` for failures and a union type as `T` when there are several
different **successes**.

## Supporting packages with pinned versions for .NET 10

| Package | Version for net10.0 | License | Use |
|---|---|---|---|
| `Microsoft.AspNetCore.OpenApi` | 10.0.15 | MIT | OpenAPI document |
| `Microsoft.AspNetCore.TestHost` / `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | In-memory HTTP tests |
| `Microsoft.EntityFrameworkCore.*` | 10.0.15 | MIT | EF Core 10 |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 | PostgreSQL License (permissive) | PostgreSQL provider |
| `Microsoft.Extensions.Http.Resilience` | 10.11.1 | MIT | `HttpClient` retries and circuit breaker |
| `EntityFrameworkCore.Exceptions.SqlServer` / `.PostgreSQL` | 10.0.2 | Apache-2.0 | Typed EF Core 10 exceptions (do not use 11.x) |
| `xunit.v3` | 4.0.3 | Apache-2.0 | Tests (net8.0+, verified on net10.0) |
| `BenchmarkDotNet` | 0.15.8 | MIT | Measurements |

The 10.0.x patch versions change every month: use the latest **of the 10 line** as an exact version in Central Package Management (no
wildcards, see the supply-chain rules of the `dotnet-owasp-security` skill), and update it with
`dotnet outdated`/`dotnet list package --outdated`, discarding the 11.x versions.
