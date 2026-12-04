# Sources and verification

Consulted in December 2026 on learn.microsoft.com and in the source repositories `dotnet/docs`,
`dotnet/runtime` and `dotnet/AspNetCore.Docs`. Everything marked as C# 15 / .NET 11 was excluded.

## Contents
- [Official C# and .NET conventions](#official-c-and-net-conventions)
- [Framework Design Guidelines](#framework-design-guidelines)
- [XML documentation](#xml-documentation)
- [C# 14 language](#c-14-language)
- [Code analysis and style](#code-analysis-and-style)
- [Data, serialization and interop](#data-serialization-and-interop)
- [Libraries cited](#libraries-cited)
- [Policies specific to this skill](#policies-specific-to-this-skill)
- [Practical verification (SDK 10.0.404)](#practical-verification-sdk-100404)

## Official C# and .NET conventions

- [Common C# code conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions) — `var`, strings, constructors, collections, LINQ, `using`, comment style, formatting.
- [C# identifier naming rules and conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names) — PascalCase/camelCase, `_camelCase`, `s_`, `t_`, primary constructors, type parameters.
- [.NET Runtime — C# Coding Style](https://github.com/dotnet/runtime/blob/main/docs/coding-guidelines/coding-style.md) — the 20 runtime rules (the source the documentation adopts its conventions from).
- [dotnet/docs `.editorconfig`](https://github.com/dotnet/docs/blob/main/.editorconfig) — the starting point Microsoft recommends, used for this skill's `.editorconfig`.
- [Unit testing best practices](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices) — `Method_Scenario_ExpectedBehavior` names and the Arrange/Act/Assert structure.
- [Task-based asynchronous pattern (TAP)](https://learn.microsoft.com/en-us/dotnet/standard/asynchronous-programming-patterns/task-based-asynchronous-pattern-tap) — `Async` suffix, `TaskAsync`, combinators.

## Framework Design Guidelines

- [Naming guidelines](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/naming-guidelines): [capitalization](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/capitalization-conventions), [general conventions](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/general-naming-conventions), [namespaces](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/names-of-namespaces), [types](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/names-of-classes-structs-and-interfaces), [members](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/names-of-type-members), [parameters](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/naming-parameters), [resources](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/naming-resources).
- Member design: [properties](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/property), [constructors](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/constructor), [fields](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/field), [events](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/event), [overloading](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/member-overloading), [parameters](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/parameter-design), [extension methods](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/extension-methods), [enums](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/enum).
- Extensibility: [sealing](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/sealing), [protected members](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/protected-members), [class or struct](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/choosing-between-class-and-struct), [collections](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/guidelines-for-collections), [standard exceptions](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/using-standard-exception-types).

## XML documentation

- [Generate XML API documentation comments](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/xmldoc/)
- [Recommended XML tags](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/xmldoc/recommended-tags) — `<safety>` was excluded (C# 15, preview).
- [Example XML documentation comments](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/xmldoc/examples)
- [Populate XML doc comments into OpenAPI (ASP.NET Core 10)](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0)

## C# 14 language

- [What's new in C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14)
- [`field` keyword](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/field)
- [Extension members](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/tutorials/extension-members)
- [Primary constructors](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/tutorials/primary-constructors)
- [Properties](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/properties) and [`required`](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/required)

## Code analysis and style

- [Code analysis in .NET](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/overview) — `EnforceCodeStyleInBuild`, `AnalysisLevel`.
- [Code-style rules (IDExxxx)](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/) and [options](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/code-style-rule-options)
- [Naming rules](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/naming-rules) — ordering by specificity, intersection rule for `const`.
- [Naming rules (CA17xx)](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/naming-warnings)
- [dotnet format](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)

## Data, serialization and interop

- [Customize property names (System.Text.Json)](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/customize-properties) — `JsonPropertyName`, `JsonNamingPolicy`; the `[JsonNamingPolicy]` attribute was excluded (.NET 11).
- [Native interoperability best practices](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/best-practices) — `LibraryImport`, native names, `SafeHandle`.
- [EF Core backing fields](https://learn.microsoft.com/en-us/ef/core/modeling/backing-field)

## Libraries cited

| Package | Version | License | Compatibility |
|---|---|---|---|
| `Riok.Mapperly` | 4.3.1 | Apache-2.0 | Generator (netstandard2.0), verified on `net10.0` |
| `Dapper` | 2.1.100 | Apache-2.0 | Targets `net10.0` |
| `Mapster` | — | MIT | Alternative; check the version before using it |
| `xunit.v3` | 4.0.3 | Apache-2.0 | Verified on `net10.0` |
| `Microsoft.Extensions.Logging.Abstractions` | 10.0.15 | MIT | 10.x line |
| `Microsoft.EntityFrameworkCore.Sqlite` / `Microsoft.Data.Sqlite` | 10.0.15 | MIT | 10.x line; used only to verify the examples of this skill, not as a test strategy (`dotnet-testing`) |

Excluded because of a commercial license: AutoMapper 15+.

## Policies specific to this skill

These rules are not literally in the Microsoft documentation; they are decisions of this skill,
consistent with it:

- All code, comments and documentation in English, whatever the user's language (the Microsoft
  documentation writes all its code in English and does not localize code comments).
- Comments that explain why; TODOs with a traceable reference.
- Member order beyond "fields first".
- The choice between the three ways of receiving injected dependencies (based on rule 20 of the
  runtime style and the primary constructors tutorial).

## Practical verification (SDK 10.0.404)

Environment: .NET SDK 10.0.404, runtime 10.0.15, C# 14, macOS arm64.

- `assets/examples` (20 files) compiles with the `assets/config` configuration
  (`TreatWarningsAsErrors`, `latest-recommended`, `EnforceCodeStyleInBuild`,
  `GenerateDocumentationFile`) with **0 warnings**, and `dotnet format --verify-no-changes`
  finds no changes.
- `assets/tests/OrderTests.cs`: 5 xunit.v3 tests pass; CA1707/CS1591 disabled by
  `Directory.Build.targets`.
- File with deliberate violations: detected IDE1006 (10 naming cases), IDE0161, IDE0065,
  IDE0005, IDE0040, IDE0036, IDE0044, IDE0011, IDE2000, IDE2001, IDE0055, IDE0060, CA1852,
  CA1711, CA1715, CA1051, CA1707, CA2227, CS1591; IDE0049 and IDE0003 only with `dotnet format`.
- EF Core 10.0.15 + SQLite: `_lines` field discovered for the `Lines` navigation; a property with
  `field` mapped to `<Notes>k__BackingField`; data saved and read back.
- Dapper 2.1.100 with `MatchNamesWithUnderscores` assigns `snake_case` columns to `init`
  properties; Mapperly 4.3.1 generates the mapping; the System.Text.Json context with
  `SnakeCaseLower` serializes in `snake_case`.
- CS9124 when a primary constructor parameter is stored in a field and also used in a method;
  `#pragma warning disable IDE1006` accepts `t_` fields in the build and in `dotnet format`.
- `scripts/audit-standards.sh`: the 9 rules detected in a test file; 0 findings in the skill's
  examples.
