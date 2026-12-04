# Sources

Consulted in December 2026.

## Hands-on verification (SDK 10.0.404)

- All the C# code in the references and in `assets/code` compiles in an ASP.NET Core 10 API and
  was run in integration tests (headers, authorization by default, strict JSON,
  size and rate limits, Problem Details, SSRF, path traversal, regex with a timeout,
  password hashing, AES-GCM, HMAC, tenant filter per `DbContext` instance).
- Analyzer rules confirmed by building insecure code with `AnalysisModeSecurity=All`.
- The default value of `PasswordHasher` in .NET 10 was read at runtime (PBKDF2-HMAC-SHA512, 100,000).
- Licenses of the libraries mentioned were checked against the nuget.org API.
- **Not run**: the SQL scripts in `databases.md` (no SQL Server or
  PostgreSQL servers were available); they follow each engine's official documentation.

The code blocks omit `using` directives. In addition to the web SDK's implicit ones, they use:
`System.Buffers.Text`, `System.Data.Common`, `System.Diagnostics`, `System.Globalization`,
`System.Net`, `System.Security.Claims`, `System.Security.Cryptography`, `System.Text`,
`System.Text.Json.Serialization`, `System.Text.RegularExpressions`, `System.Xml`,
`Microsoft.AspNetCore.Authentication(.JwtBearer)`, `Microsoft.AspNetCore.Authorization`,
`Microsoft.AspNetCore.DataProtection`, `Microsoft.AspNetCore.Diagnostics`,
`Microsoft.AspNetCore.Identity`, `Microsoft.EntityFrameworkCore(.Diagnostics)`,
`Microsoft.EntityFrameworkCore.Storage.ValueConversion`, `Microsoft.IdentityModel.Tokens`,
`NSec.Cryptography`.

## OWASP and CWE
- [OWASP Top 10:2025](https://owasp.org/Top10/2025/) — list and [introduction with the changes from 2021](https://owasp.org/Top10/2025/0x00_2025-Introduction/).
- [OWASP API Security Top 10 (2023)](https://owasp.org/API-Security/)
- [OWASP ASVS 5.0.0](https://github.com/OWASP/ASVS) — chapters V1–V17 and levels L1–L3.
- [CWE Top 25 (2025)](https://cwe.mitre.org/top25/archive/2025/2025_cwe_top25.html)
- [OWASP Cheat Sheet Series](https://cheatsheetseries.owasp.org/): [.NET Security](https://cheatsheetseries.owasp.org/cheatsheets/DotNet_Security_Cheat_Sheet.html), [Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html), [SQL Injection Prevention](https://cheatsheetseries.owasp.org/cheatsheets/SQL_Injection_Prevention_Cheat_Sheet.html), [Mass Assignment](https://cheatsheetseries.owasp.org/cheatsheets/Mass_Assignment_Cheat_Sheet.html), [Deserialization](https://cheatsheetseries.owasp.org/cheatsheets/Deserialization_Cheat_Sheet.html), [Logging](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html), [Secrets Management](https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html), [HTTP Headers](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html), [Input Validation](https://cheatsheetseries.owasp.org/cheatsheets/Input_Validation_Cheat_Sheet.html), [Threat Modeling](https://cheatsheetseries.owasp.org/cheatsheets/Threat_Modeling_Cheat_Sheet.html)

## Microsoft .NET 10 and ASP.NET Core 10
- [What's new in ASP.NET Core in .NET 10](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0) — passkeys, Minimal API validation, 401/403 responses for cookie-authenticated APIs.
- [Passkeys in ASP.NET Core Identity](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys/)
- [What's new in .NET 10 libraries](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/libraries) — ML-KEM, ML-DSA, SLH-DSA, strict JSON.
- [What's new in the .NET 10 SDK](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/sdk) — package pruning.
- [Auditing package dependencies (NuGetAudit)](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages)
- [BinaryFormatter security guide](https://learn.microsoft.com/en-us/dotnet/standard/serialization/binaryformatter-security-guide)
- [Security rules (CAxxxx)](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/security-warnings)
- [ASP.NET Core security overview](https://learn.microsoft.com/en-us/aspnet/core/security/)
- [Policy-based and resource-based authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resourcebased)
- [Rate limiting middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit)
- [Data Protection](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/introduction)
- [EF Core: SQL queries](https://learn.microsoft.com/en-us/ef/core/querying/sql-queries) and [global query filters](https://learn.microsoft.com/en-us/ef/core/querying/filters)

## Databases
- [SQL Server Row-Level Security](https://learn.microsoft.com/en-us/sql/relational-databases/security/row-level-security)
- [SESSION_CONTEXT](https://learn.microsoft.com/en-us/sql/t-sql/functions/session-context-transact-sql)
- [Always Encrypted](https://learn.microsoft.com/en-us/sql/relational-databases/security/encryption/always-encrypted-database-engine)
- [SqlClient encryption and certificate validation](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation)
- [PostgreSQL Row Security Policies](https://www.postgresql.org/docs/current/ddl-rowsecurity.html)
- [PostgreSQL client authentication (pg_hba.conf)](https://www.postgresql.org/docs/current/auth-pg-hba-conf.html) and [password authentication (SCRAM)](https://www.postgresql.org/docs/current/auth-password.html)
- [pgAudit](https://www.pgaudit.org/)

## Tools and libraries (licenses verified)
- `HtmlSanitizer` (MIT), `NSec.Cryptography` (MIT), `Microsoft.Extensions.Compliance.Redaction` (MIT),
  `Microsoft.AspNetCore.Authentication.JwtBearer` (MIT), `CycloneDX` (Apache-2.0).
- [ZAP](https://www.zaproxy.org/) (Apache-2.0), [Gitleaks](https://github.com/gitleaks/gitleaks) (MIT), [Trivy](https://github.com/aquasecurity/trivy) (Apache-2.0).
- Excluded because of its license: `SecurityCodeScan` (LGPL-3.0).
