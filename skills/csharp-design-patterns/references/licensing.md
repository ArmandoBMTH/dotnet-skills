# Dependency license policy

**Mandatory rule**: the software is for commercial use. Only **free, royalty-free libraries with a
permissive license** that allows commercial use are used, recommended or
added. No paid library, no library with a commercial license, a revenue threshold or strong
copyleft, even if the project "already has a license". If a required library does not comply, the
feature is implemented with the BCL / `Microsoft.Extensions.*` or a permissive alternative is chosen.

## Contents
- [License classification](#license-classification)
- [Libraries that became commercial](#libraries-that-became-commercial)
- [Allowed alternatives by need](#allowed-alternatives-by-need)
- [How to verify before adding a package](#how-to-verify-before-adding-a-package)
- [Enforcement rules](#enforcement-rules)

## License classification

| Category | Licenses (SPDX identifier) | Decision |
|---|---|---|
| Permissive | `MIT`, `Apache-2.0`, `BSD-2-Clause`, `BSD-3-Clause`, `ISC`, `Zlib`, `PostgreSQL`, `MS-PL`, `BSL-1.0`, `Unlicense`, `0BSD` | ✅ Allowed |
| Weak copyleft | `LGPL-2.1`, `LGPL-3.0`, `MPL-2.0`, `EPL-2.0` | ❌ Forbidden (copyleft obligations on distribution) |
| Strong or network copyleft | `GPL-*`, `AGPL-*`, `SSPL`, `RPL-1.5` | ❌ Forbidden |
| Commercial or restricted | "Community" licenses with a revenue threshold, Polyform Noncommercial, "Split License", proprietary licenses in a file | ❌ Forbidden |
| No declared license or non-standard license file | — | ⛔ Review the text; when in doubt, do not use |
| Documented exception: free, redistributable native Microsoft components | `Microsoft.Data.SqlClient.SNI.runtime`, `Microsoft.Identity.Client.NativeInterop` (Microsoft Software License Terms, free of charge, with distribution rights) | ✅ Allowed: mandatory dependencies of the official SQL Server provider |

## Libraries that became commercial

The license **can change between versions**. Data verified on NuGet (December 2026):

| Package | Last free version (license) | Since | Current license | Allowed alternative |
|---|---|---|---|---|
| MediatR | 12.x (Apache-2.0) | 13.0.0 | RPL-1.5 or commercial (Lucky Penny) | Custom dispatcher ([cqrs.md](cqrs.md#dispatcher-mediator)), `Mediator` by martinothamar (MIT), Wolverine (MIT) |
| AutoMapper | 14.x (MIT) | 15.0.0 | RPL-1.5 or commercial (Lucky Penny) | Explicit mapping, `Select` projections, Mapperly (`Riok.Mapperly`, Apache-2.0), Mapster (MIT) |
| MassTransit | 8.x (Apache-2.0) | 9.0.0 | Commercial (Massient) | Wolverine (MIT), Rebus (MIT), `Channel<T>` + custom Outbox |
| FluentAssertions | 7.x (Apache-2.0) | 8.0.0 | Xceed, non-commercial only | AwesomeAssertions (Apache-2.0), Shouldly (BSD-3-Clause) |
| SixLabors.ImageSharp | 2.x (Apache-2.0) | 3.0.0 | Six Labors Split License | SkiaSharp (MIT) |
| QuestPDF | 2022.x (MIT) | 2023.4.0 | Dual: Community with a revenue threshold / commercial | SkiaSharp `SKDocument.CreatePdf` (MIT) |
| PDFsharp / MigraDoc | 6.2.4 (MIT) | 6.5.0 | AGPL-3.0-only | SkiaSharp (MIT) |
| EPPlus | 4.5.x (LGPL) | 5.x | Polyform Noncommercial | ClosedXML (MIT), MiniExcel (Apache-2.0) |
| iText | — | — | AGPL-3.0 or commercial | SkiaSharp (MIT) |
| Duende IdentityServer | — | — | Commercial | OpenIddict (Apache-2.0) |
| Hangfire | — | — | LGPL-3.0 or commercial | `BackgroundService` + `PeriodicTimer`, Quartz.NET (Apache-2.0) |
| NServiceBus | — | — | Commercial (Particular) | Wolverine (MIT), Rebus (MIT) |
| Microsoft.Testing.Extensions.CodeCoverage | — | — | Free, but Microsoft's proprietary library license | `coverlet.MTP` (MIT) |

Specific versions are also forbidden regardless of the package license: **Moq 4.20.0** shipped
SponsorLink, which read developers' e-mail addresses at build time (use NSubstitute, BSD-3-Clause).
`check-licenses.sh` reports all of the above as `FORBIDDEN`.

Using an old version that was still free is legal, but it **does not receive security
patches**: prefer the maintained permissive alternative.

## Allowed alternatives by need

First the BCL and `Microsoft.Extensions.*` (MIT); then these libraries, all verified
as permissive:

| Need | Built-in option | Allowed library |
|---|---|---|
| Mediator / CQRS | Custom dispatcher | `Mediator` (MIT), `WolverineFx` (MIT) |
| Object mapping | Extension methods, `Select` | `Riok.Mapperly` (Apache-2.0), `Mapster` (MIT) |
| Validation | `System.ComponentModel.DataAnnotations` | `FluentValidation` (Apache-2.0) |
| Service registration / decorators | `Microsoft.Extensions.DependencyInjection` | `Scrutor` (MIT) |
| Specifications | Custom implementation ([data-access.md](data-access.md#specification)) | `Ardalis.Specification` (MIT) |
| HTTP resilience | — | `Microsoft.Extensions.Http.Resilience` (MIT), `Polly.Core` (BSD-3-Clause) |
| Caching | `HybridCache`, `IMemoryCache` | `Microsoft.Extensions.Caching.Hybrid` (MIT) |
| Data access | EF Core (MIT) | `Dapper` (Apache-2.0), `Npgsql.EntityFrameworkCore.PostgreSQL` (PostgreSQL) |
| Scheduled jobs | `BackgroundService` + `PeriodicTimer` | `Quartz` (Apache-2.0) |
| Messaging | `Channel<T>` | `WolverineFx` (MIT), `Rebus` (MIT) |
| PDF and images | — | `SkiaSharp` (MIT) |
| Excel | — | `ClosedXML` (MIT), `MiniExcel` (Apache-2.0) |
| Structured logging | `ILogger` + `[LoggerMessage]` | `Serilog` (Apache-2.0) |
| API documentation | `Microsoft.AspNetCore.OpenApi` | `Scalar.AspNetCore` (MIT), `Swashbuckle.AspNetCore` (MIT) |
| Identity / OAuth | ASP.NET Core Identity | `OpenIddict` (Apache-2.0) |
| Testing | — | `xunit.v3` (Apache-2.0), `NSubstitute` (BSD-3-Clause), `Shouldly` (BSD-3-Clause), `AwesomeAssertions` (Apache-2.0), `Bogus` (MIT), `Testcontainers` (MIT) |
| Benchmarks | — | `BenchmarkDotNet` (MIT) |

## How to verify before adding a package

1. Check the license **of the exact version** on nuget.org (*License* field) or with the
   script, which also checks transitive dependencies:

   ```bash
   bash ${CLAUDE_SKILL_DIR}/scripts/check-licenses.sh <path/to/project-or-solution>
   ```

2. If the license is a file (not an SPDX identifier), read the full text: phrases
   such as *Community License*, *revenue*, *non-commercial*, *Split License* or *Reciprocal*
   mean it **cannot** be used.
3. Review the project's `CHANGELOG`/announcements: several libraries announced the license
   change before publishing it.
4. Pin the version (`Version="x.y.z"`) and run the script again when updating packages.

## Enforcement rules

- Never add a forbidden package, not even "temporarily" or for tests.
- If the existing code already uses one, **propose replacing it** with the alternative from the table;
  do not expand its usage.
- When updating versions, verify the license again: a minor update can
  change it (PDFsharp 6.2.4 → 6.5.0).
- If there is no permissive alternative, implement the feature with the BCL and document the
  decision in the design template.
