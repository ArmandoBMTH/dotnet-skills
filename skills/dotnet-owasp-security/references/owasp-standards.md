# OWASP and CWE standards applied to .NET

Map of the current standards (December 2026) to concrete .NET 10 controls and to the
reference in this skill where they are implemented.

## Contents
- [OWASP Top 10:2025](#owasp-top-102025)
- [OWASP API Security Top 10 (2023)](#owasp-api-security-top-10-2023)
- [OWASP ASVS 5.0](#owasp-asvs-50)
- [CWE Top 25 (2025)](#cwe-top-25-2025)
- [How to use the standards](#how-to-use-the-standards)

## OWASP Top 10:2025

Published in November 2025; the first update since 2021.

| # | Category | Change from 2021 | Main controls in .NET | Reference |
|---|---|---|---|---|
| A01 | Broken Access Control | Still 1st; **absorbs SSRF** | Authenticated fallback policy, resource-based authorization, tenant filters, RLS, SSRF protection | [aspnetcore.md](aspnetcore.md#authorization), [data-access-efcore.md](data-access-efcore.md#data-access-control), [csharp-secure-coding.md](csharp-secure-coding.md#ssrf) |
| A02 | Security Misconfiguration | Rises from 5th to 2nd | Headers, HSTS, no development error pages, Kestrel limits, `AllowedHosts`, secure database configuration | [aspnetcore.md](aspnetcore.md#secure-host-configuration), [databases.md](databases.md) |
| A03 | Software Supply Chain Failures | **New** (broadens "Vulnerable and Outdated Components") | NuGetAudit, lock files, package source mapping, SBOM, licenses, CI | [supply-chain.md](supply-chain.md) |
| A04 | Cryptographic Failures | Drops from 2nd | Password hashing (PBKDF2/Argon2id), AES-GCM, Data Protection, TLS, secure RNG | [cryptography.md](cryptography.md) |
| A05 | Injection | Drops from 3rd | SQL parameters, interpolated `FromSql`, output encoding, `ArgumentList`, XML without DTD | [data-access-efcore.md](data-access-efcore.md#sql-injection), [csharp-secure-coding.md](csharp-secure-coding.md#injection) |
| A06 | Insecure Design | Drops from 4th | Threat modeling, secure patterns, business limits, fail closed | [threat-modeling.md](threat-modeling.md), [secure-design-patterns.md](secure-design-patterns.md) |
| A07 | Authentication Failures | Renamed (formerly "Identification and Authentication Failures") | ASP.NET Core Identity, passkeys, lockout, MFA, strict JWT validation, secure cookies | [aspnetcore.md](aspnetcore.md#authentication) |
| A08 | Software or Data Integrity Failures | Unchanged | No `BinaryFormatter`, strict JSON, signatures/HMAC, package and CI integrity | [csharp-secure-coding.md](csharp-secure-coding.md#deserialization), [cryptography.md](cryptography.md#integrity-and-signatures) |
| A09 | Security Logging and Alerting Failures | Renamed (formerly "...Monitoring Failures") | Security events, redaction of sensitive data, alerts | [logging-errors.md](logging-errors.md#security-logging) |
| A10 | Mishandling of Exceptional Conditions | **New** | Global handler, Problem Details without internal details, fail closed, no swallowed exceptions | [logging-errors.md](logging-errors.md#handling-exceptional-conditions) |

## OWASP API Security Top 10 (2023)

The current edition for APIs (no newer edition has been published).

| # | Risk | Control in .NET |
|---|---|---|
| API1 | Broken Object Level Authorization (BOLA) | Resource-based authorization on every access by id; filter by owner/tenant in the query |
| API2 | Broken Authentication | Identity / OIDC, validated JWT, limits on authentication endpoints |
| API3 | Broken Object Property Level Authorization | Explicit input and output DTOs (no exposed entities, no *overposting*) |
| API4 | Unrestricted Resource Consumption | Rate limiter, body size, pagination with a maximum, timeouts |
| API5 | Broken Function Level Authorization | Per-endpoint policies (`RequireAuthorization("policy")`), roles/permissions on administrative operations |
| API6 | Unrestricted Access to Sensitive Business Flows | Per-flow limits, provider-side CAPTCHA, abuse detection |
| API7 | Server Side Request Forgery | `SsrfProtection` and destination allowlists |
| API8 | Security Misconfiguration | Host baseline, restricted CORS, OpenAPI not exposed in production |
| API9 | Improper Inventory Management | API versioning, version retirement, endpoint inventory |
| API10 | Unsafe Consumption of APIs | Treat third-party responses as untrusted input: validate, limit size, timeouts |

## OWASP ASVS 5.0

ASVS 5.0.0 (May 2025): ~350 requirements in 17 chapters and three levels.

| Level | Purpose |
|---|---|
| L1 | Minimum (~20% of the requirements) |
| L2 | The target for most applications (L1 + L2 ≈ 70%) |
| L3 | High-risk applications (all requirements) |

| Chapter | Topic | Skill reference |
|---|---|---|
| V1 | Encoding and Sanitization | [csharp-secure-coding.md](csharp-secure-coding.md#injection) |
| V2 | Validation and Business Logic | [csharp-secure-coding.md](csharp-secure-coding.md#input-validation), [secure-design-patterns.md](secure-design-patterns.md) |
| V3 | Web Frontend Security | [aspnetcore.md](aspnetcore.md#headers-https-and-cors) |
| V4 | API and Web Service | [aspnetcore.md](aspnetcore.md) |
| V5 | File Handling | [csharp-secure-coding.md](csharp-secure-coding.md#files-and-paths) |
| V6 | Authentication | [aspnetcore.md](aspnetcore.md#authentication), [cryptography.md](cryptography.md#passwords) |
| V7 | Session Management | [aspnetcore.md](aspnetcore.md#cookies-and-session) |
| V8 | Authorization | [aspnetcore.md](aspnetcore.md#authorization), [data-access-efcore.md](data-access-efcore.md#data-access-control) |
| V9 | Self-contained Tokens | [aspnetcore.md](aspnetcore.md#jwt-bearer) |
| V10 | OAuth and OIDC | [aspnetcore.md](aspnetcore.md#jwt-bearer) |
| V11 | Cryptography | [cryptography.md](cryptography.md) |
| V12 | Secure Communication | [cryptography.md](cryptography.md#tls), [databases.md](databases.md#encryption-in-transit-and-at-rest) |
| V13 | Configuration | [aspnetcore.md](aspnetcore.md#secure-host-configuration), [supply-chain.md](supply-chain.md) |
| V14 | Data Protection | [cryptography.md](cryptography.md#protected-data-in-the-application), [databases.md](databases.md) |
| V15 | Secure Coding and Architecture | [csharp-secure-coding.md](csharp-secure-coding.md), [secure-design-patterns.md](secure-design-patterns.md) |
| V16 | Security Logging and Error Handling | [logging-errors.md](logging-errors.md) |
| V17 | WebRTC | Outside the scope of this skill |

Requirement identifier: `<chapter>.<section>.<requirement>`, versioned as `v5.0.0-1.2.5`.
Checklist by chapter: [../assets/security-review-checklist.md](../assets/security-review-checklist.md).

## CWE Top 25 (2025)

Published on December 10, 2025 (MITRE/CISA). Relevance for managed C#:

| Rank | CWE | Weakness | In .NET |
|---|---|---|---|
| 1 | CWE-79 | Cross-site Scripting | Razor encodes by default; do not use `Html.Raw`/`MarkupString` with user data; CSP |
| 2 | CWE-89 | SQL Injection | Parameters; EF1003 detects concatenation in `FromSqlRaw` |
| 3 | CWE-352 | CSRF | Antiforgery on forms and cookies; `SameSite` |
| 4 | CWE-862 | Missing Authorization | Fallback policy; authorization tests per endpoint |
| 5 | CWE-787 | Out-of-bounds Write | Only with `unsafe`, `stackalloc`, interop or `Unsafe.*` |
| 6 | CWE-22 | Path Traversal | `SafeFileStorage.ResolveInsideRoot` |
| 7 | CWE-416 | Use After Free | Only with interop/pointers; in managed code, `ObjectDisposedException` |
| 8 | CWE-125 | Out-of-bounds Read | Same as CWE-787 |
| 9 | CWE-78 | OS Command Injection | `ProcessStartInfo.ArgumentList`, no shell |
| 10 | CWE-94 | Code Injection | No dynamic compilation/evaluation of input (Roslyn scripting, `Expression` from text) |
| 11 | CWE-120 | Classic Buffer Overflow | Interop / `unsafe` |
| 12 | CWE-434 | Unrestricted Upload | Allowlist + file signature + size |
| 13 | CWE-476 | NULL Pointer Dereference | Nullable reference types, `ThrowIfNull` |
| 14 | CWE-121 | Stack-based Buffer Overflow | `stackalloc` with a bounded length |
| 15 | CWE-502 | Deserialization of Untrusted Data | `System.Text.Json` into your own types; no `TypeNameHandling` |
| 16 | CWE-122 | Heap-based Buffer Overflow | Interop / `unsafe` |
| 17 | CWE-863 | Incorrect Authorization | Resource-based authorization; test other-user cases |
| 18 | CWE-20 | Improper Input Validation | Allowlist validation at the boundary |
| 19 | CWE-284 | Improper Access Control | Least privilege in the app and the database |
| 20 | CWE-200 | Exposure of Sensitive Information | Output DTOs, generic errors, redaction in logs |
| 21 | CWE-306 | Missing Authentication for Critical Function | Fallback policy; `[AllowAnonymous]` only when explicit |
| 22 | CWE-918 | SSRF | `SsrfProtection` |
| 23 | CWE-77 | Command Injection | Same as CWE-78 |
| 24 | CWE-639 | Authorization Bypass Through User-Controlled Key | BOLA: verify ownership of the resource |
| 25 | CWE-770 | Allocation Without Limits | Size limits, pagination, rate limiter, bounded reads |

## How to use the standards

- **Top 10** to prioritize and communicate risks; **ASVS** to verify (testable
  requirements); **API Top 10** for endpoints; **CWE** to classify findings.
- Choose the ASVS level at the start (L2 by default) and record it in the threat model.
- Every finding from the skill's scanner states its OWASP category and its CWE.
