---
name: dotnet-owasp-security
description: Applies OWASP security (Top 10:2025, API Security Top 10 2023, ASVS 5.0, CWE Top 25 2025) to C# 14 / .NET 10 applications across every layer - ASP.NET Core authentication, authorization, headers, limits and errors; secure C# coding (injection, deserialization, SSRF, files, regex, crypto); Entity Framework Core and SQL Server/PostgreSQL hardening (parameterization, tenant isolation, row-level security, least privilege, encryption, auditing); secure design patterns and threat modeling; and supply chain controls. Use whenever writing, reviewing or designing code that handles users, credentials, permissions, external input, files, HTTP calls, databases, secrets, cryptography, dependencies or error handling, and when asked about security, OWASP, vulnerabilities or hardening.
when_to_use: Trigger on "security", "OWASP", "vulnerability", "SQL injection", "XSS", "CSRF", "authentication", "authorization", "JWT", "login", "password", "encryption", "secrets", "permissions", "multi-tenant", "file upload", "webhook", "audit", "hardening", "ASVS", "pentest", "security review".
argument-hint: "[review <path> | scan <path> | design <feature> | harden <layer>]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: "OWASP Top 10:2025, OWASP API Security Top 10 2023, OWASP ASVS 5.0.0, CWE Top 25 2025"
---

# OWASP security in C# / .NET 10

Goal: make all new or reviewed code meet the current OWASP standards across **every
layer**: design, language, ASP.NET Core, data access, database and supply
chain, with concrete, verifiable .NET 10 controls.

Arguments received: $ARGUMENTS

## Principles

1. **Deny by default**: authentication is mandatory unless an exception is declared; allowlists
   instead of denylists.
2. **Fail closed**: on an error in authentication, authorization, validation or encryption, access is
   denied.
3. **Defense in depth**: every important control has a second barrier (filter in the
   query + RLS; validation in the API + a `CHECK` in the database).
4. **Least privilege**: users, database identities, tokens and pipelines get only what is
   strictly necessary.
5. **Do not reinvent**: Identity, Data Protection, TLS and the platform's cryptographic APIs.
6. **Verifiable**: every control has a test, an analyzer rule or an item on the
   ASVS checklist.

## Workflow

```
- [ ] 1. Context: data handled, actors, trust boundaries, ASVS level (L2 by default)
- [ ] 2. Threat model (STRIDE + abuse cases) if the feature is sensitive
- [ ] 3. Apply the controls for each affected layer (table below)
- [ ] 4. Scan: security-scan.sh (patterns + analyzers + vulnerable packages)
- [ ] 5. Automated security tests for the new controls
- [ ] 6. Go through the ASVS checklist and record the evidence
```

## Controls by layer

| Layer | What to review | Reference |
|---|---|---|
| Standards | Top 10:2025, API Top 10, ASVS 5.0 by chapter, CWE Top 25 | [references/owasp-standards.md](references/owasp-standards.md) |
| Design | Threats, trust boundaries, business logic abuse | [references/threat-modeling.md](references/threat-modeling.md) |
| Patterns | Authorization decorator, fail closed, idempotency, risks of each pattern | [references/secure-design-patterns.md](references/secure-design-patterns.md) |
| ASP.NET Core | Identity, passkeys, JWT, cookies, resource-based authorization, CSRF, CORS, headers, limits | [references/aspnetcore.md](references/aspnetcore.md) |
| C# language | Validation, injection, ReDoS, deserialization, XML, files, SSRF, randomness | [references/csharp-secure-coding.md](references/csharp-secure-coding.md) |
| Cryptography | Passwords (PBKDF2/Argon2id), AES-GCM, HMAC, Data Protection, TLS, post-quantum | [references/cryptography.md](references/cryptography.md) |
| EF Core | SQL injection (EF1003), tenant filters, DTOs, limits, sensitive data, auditing | [references/data-access-efcore.md](references/data-access-efcore.md) |
| SQL Server / PostgreSQL | Least privilege, RLS, authentication, encryption, auditing | [references/databases.md](references/databases.md) |
| Logging and errors | Security events, redaction, alerts, exception handling (A10) | [references/logging-errors.md](references/logging-errors.md) |
| Supply chain | NuGetAudit, lock files, package source mapping, SBOM, CI/CD, containers | [references/supply-chain.md](references/supply-chain.md) |
| Verification | Verified analyzers, scanner, tests, DAST, ASVS | [references/testing-verification.md](references/testing-verification.md) |

## Rules that are never broken

- SQL is always parameterized (interpolated `FromSql` yes; concatenated `FromSqlRaw` never).
- No secrets in code, in versioned `appsettings*.json` files or in logs.
- No `BinaryFormatter`, no `TypeNameHandling` other than `None`, no MD5/SHA-1/DES/ECB for
  security, no `Random` for tokens, and no disabled certificate validation.
- Passwords: Identity with `IterationCount` ≥ 220,000 (its default in .NET 10 is
  100,000) or Argon2id; never fast hashes.
- Server-side authorization for **every** access by identifier (BOLA); filter by
  tenant in the query and, in multi-tenant systems, RLS in the database.
- Inputs and outputs through DTOs: never bind or return entities.
- Errors to the client as generic Problem Details; details only in the logs.
- Only free, permissively licensed dependencies, audited by NuGetAudit.
- Only .NET 10 / C# 14: `Microsoft.*` packages on their 10.x line (with up-to-date patches); no
  .NET 11 APIs or packages.

## Utilities and templates

```bash
bash ${CLAUDE_SKILL_DIR}/scripts/security-scan.sh <repo|project|solution>                    # Full.
bash ${CLAUDE_SKILL_DIR}/scripts/security-scan.sh <repo> --patterns-only --min-severity medium # Quick.
```

A reviewed finding is suppressed with `security-scan: ignore SECnnn` and the reason, in a comment on the same line or
the line above; a justified `#pragma warning disable CA5394` also silences SEC007.

| File | Purpose |
|---|---|
| [assets/code/SecurityBaseline.cs](assets/code/SecurityBaseline.cs) | ASP.NET Core baseline: authorization by default, limits, strict JSON, rate limiter, HSTS, proxies, Problem Details |
| [assets/code/SecurityHeadersMiddleware.cs](assets/code/SecurityHeadersMiddleware.cs) | OWASP security headers |
| [assets/code/SsrfProtection.cs](assets/code/SsrfProtection.cs) | `HttpClient` hardened against SSRF (real IP, no private networks or redirects) |
| [assets/code/SafeFileStorage.cs](assets/code/SafeFileStorage.cs) | File uploads without path traversal or dangerous types |
| [assets/Directory.Build.props](assets/Directory.Build.props) | Security analyzers, NuGetAudit, lock file, build errors for critical rules; merge it into an existing root `Directory.Build.props` (for example the one from `csharp-coding-standards`) |
| [assets/threat-model-template.md](assets/threat-model-template.md) | STRIDE threat model |
| [assets/security-review-checklist.md](assets/security-review-checklist.md) | Checklist by ASVS 5.0 chapter |

## Relationship with other skills

- **csharp-design-patterns**: the patterns (Decorator, Specification, State, Result, Options)
  are the foundation of several controls; its license policy applies to every dependency.
- **entity-framework-core**: connections, migrations and schema; this skill adds the
  security layer (parameters, RLS, identities, encryption).
- **csharp-algorithm-complexity**: resource limits and expensive queries (DoS).
- **csharp-coding-standards**: code conventions, `.editorconfig` and analyzers in the
  build.
- **dotnet-input-validation**: allow-list validation at every trust boundary (A05 Injection,
  API3 property-level authorization).
- **dotnet-auth0**: APIs that validate Auth0 access tokens - hardened SDK registration, RBAC
  permissions, client separation (Next.js backend for frontend, mobile apps, machines) and
  token-related audit rules. Call its `AddAuth0Api` after `AddSecurityBaseline`: both set the
  fallback policy and the last registration wins; `UseSecurityBaseline` already adds
  `UseAuthentication` and `UseAuthorization`.
- **dotnet-problem-details**: error responses that never leak internals (A10).
- **dotnet-redis-patterns**: securing Valkey (TLS, ACL users, key naming) and safe caching.
- **dotnet-testing**: integration tests for authentication and authorization rules.
- **dotnet-opentelemetry**: logging and monitoring (A09) with trace correlation, no sensitive data in telemetry,
  untrusted incoming trace context.
- **dotnet-server-sent-events**: long-lived streams (concurrency limits per user, no tokens in URLs, authorization per
  event).
- **dotnet-resilience**: availability under failure (timeouts, circuit breakers, load shedding with 503, health
  probes); per-client rate limits (429) stay in this skill's baseline.
- **dotnet-clean-architecture**: where the baseline, authentication and the authorization behavior sit in a modular
  monolith (presentation building block, host, application pipeline).
- **git-no-ai-attribution**: when committing changes.

## References

- [references/owasp-standards.md](references/owasp-standards.md) — Top 10:2025, API Top 10 2023, ASVS 5.0, CWE Top 25 2025 mapped to .NET.
- [references/threat-modeling.md](references/threat-modeling.md) — STRIDE, abuse cases, requirements from design.
- [references/secure-design-patterns.md](references/secure-design-patterns.md) — patterns with security, pipeline, fail closed, idempotency.
- [references/aspnetcore.md](references/aspnetcore.md) — authentication, authorization, headers, CSRF, CORS, limits, host.
- [references/csharp-secure-coding.md](references/csharp-secure-coding.md) — secure coding in the language and the BCL.
- [references/cryptography.md](references/cryptography.md) — passwords, encryption, signatures, keys, TLS, post-quantum.
- [references/data-access-efcore.md](references/data-access-efcore.md) — secure EF Core.
- [references/databases.md](references/databases.md) — SQL Server and PostgreSQL.
- [references/logging-errors.md](references/logging-errors.md) — logging, alerts and exception handling (expected errors: `csharp-result-pattern` skill).
- [references/supply-chain.md](references/supply-chain.md) — dependencies, CI/CD, SBOM, containers.
- [references/testing-verification.md](references/testing-verification.md) — SAST, scanner, tests, DAST, ASVS.
- [references/sources.md](references/sources.md) — official sources and verification.
