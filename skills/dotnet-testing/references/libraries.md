# Libraries and tools

Dependency policy (mandatory): only permissive, royalty-free licenses valid for commercial software
(MIT, Apache-2.0, BSD or another license in the permissive allow-list of the
`csharp-design-patterns` skill), checked per exact version with its `check-licenses.sh` script.
`Microsoft.*` and `System.*` packages stay on their **10.x** line: several already have 11.x
versions that are not for `net10.0`.

Versions and licenses read from the nuget.org `.nuspec` of each version (and the license file when
the package ships one), December 2026. For packages with 11.x versions, the version listed is the
latest whose `net10.0` dependencies are all 10.x.

## Test framework and running

| Package | Version | License | Use |
|---|---|---|---|
| `xunit.v3` | 4.0.3 | Apache-2.0 | Test framework; includes Microsoft.Testing.Platform v2 |
| `xunit.v3.extensibility.core` | 4.0.3 | Apache-2.0 | Shared test-support projects (fixtures, `IAsyncLifetime`) without being a test project |
| `xunit.v3.mtp-off` | 4.0.3 | Apache-2.0 | Only to stay on VSTest deliberately |
| `Microsoft.NET.Test.Sdk` | 18.12.0 | MIT | Only for VSTest-based tools |
| `xunit.runner.visualstudio` | 4.0.1 | Apache-2.0 | Only for VSTest-based tools |
| `MSTest` | 4.5.3 | MIT | Alternative framework (do not mix with xUnit) |
| `TUnit` | 1.90.2 | MIT | Alternative framework (source-generated) |

## Doubles, time and data

| Package | Version | License | Use |
|---|---|---|---|
| `NSubstitute` | 6.2.0 | BSD-3-Clause | Stubs and mocks when a fake is not practical |
| `NSubstitute.Analyzers.CSharp` | 1.0.17 | MIT | Catches substitutes of non-virtual members |
| `FakeItEasy` | 9.0.1 | MIT | Alternative to NSubstitute |
| `Microsoft.Extensions.TimeProvider.Testing` | 10.11.1 | MIT | `FakeTimeProvider` |
| `Microsoft.Extensions.Diagnostics.Testing` | 10.11.1 | MIT | `FakeLogger`, `FakeLogCollector` (for logs that are requirements) |
| `Bogus` | 35.6.5 | MIT | Realistic values for irrelevant fields; seed it |
| `AutoFixture` | 4.18.1 | MIT | Anonymous values; prefer explicit builders |
| `FsCheck.Xunit.v3` | 3.6.0 | BSD-3-Clause | Property-based tests |
| `CsCheck` | 5.0.2 | Apache-2.0 | Property-based tests (alternative) |

## Assertions

| Package | Version | License | Use |
|---|---|---|---|
| xUnit `Assert` | (in `xunit.v3`) | Apache-2.0 | Default |
| `Shouldly` | 4.3.0 | BSD-3-Clause | Optional fluent assertions |
| `AwesomeAssertions` | 9.6.0 | Apache-2.0 | Optional; community fork of FluentAssertions 7 |
| `Verify.XunitV3` | 33.8.0 | MIT | Snapshot tests of public contracts (OpenAPI document, event schemas) |

## Integration

| Package | Version | License | Use |
|---|---|---|---|
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | `WebApplicationFactory`; 11.0.0 targets `net11.0` only |
| `Testcontainers.PostgreSql` | 4.17.0 | MIT | PostgreSQL in Docker |
| `Testcontainers.MsSql` | 4.17.0 | MIT | SQL Server in Docker (the image itself is under the Microsoft license, Developer edition) |
| `Testcontainers.Redis` | 4.17.0 | MIT | Valkey in Docker (`valkey/valkey` image) |
| `Respawn` | 7.0.0 | Apache-2.0 | Deletes test data in foreign-key order between tests |
| `Npgsql` | 10.0.4 | PostgreSQL License (permissive) | ADO.NET connection for Respawn on PostgreSQL |
| `Microsoft.Data.SqlClient` | 6.1.8 | MIT | ADO.NET connection for Respawn on SQL Server (the 6.1 line used by EF Core 10) |
| `WireMock.Net` | 2.35.0 | Apache-2.0 | Real HTTP server for stubbing other services |
| `Aspire.Hosting.Testing` | 17.0.0 | MIT | Tests of an Aspire application model (its `net10.0` dependencies are 10.x) |

## End-to-end and UI

| Package | Version | License | Use |
|---|---|---|---|
| `Microsoft.Playwright.Xunit.v3` | 1.65.2 | MIT | Playwright with xUnit v3 base classes (`PageTest`) |
| `Microsoft.TestPlatform.ObjectModel` | 18.12.0 | MIT | Reference it explicitly in the E2E project: Playwright's test adapter pulls in 17.3.0, which is under the proprietary Microsoft .NET library license |
| `bunit` | 2.15.2 | MIT | Blazor component tests (its `net10.0` dependencies are 10.0.x) |

## Quality

| Package or tool | Version | License | Use |
|---|---|---|---|
| `coverlet.MTP` | 10.1.1 | MIT | Coverage with Microsoft.Testing.Platform |
| `coverlet.collector` | 10.1.1 | MIT | Coverage with VSTest |
| `dotnet-stryker` | 5.2.0 | Apache-2.0 | Mutation testing (MTP runner in preview) |

## Not allowed or discouraged

| Package | Reason | Instead |
|---|---|---|
| `FluentAssertions` 8.x | Commercial license (Xceed) | xUnit `Assert`, `Shouldly`, `AwesomeAssertions` |
| `Moq` 4.20.0 | Shipped SponsorLink, which read developers' e-mail addresses at build time | `NSubstitute` |
| `Microsoft.Testing.Extensions.CodeCoverage` | Free but proprietary Microsoft library license | `coverlet.MTP` |
| `Microsoft.EntityFrameworkCore.InMemory` for tests | Does not behave like a relational database | Testcontainers |
| `Microsoft.*` 11.x test packages (`Mvc.Testing` 11, `Diagnostics.Testing` 11, `TimeProvider.Testing` 11) | .NET 11 line | The 10.x versions above |
