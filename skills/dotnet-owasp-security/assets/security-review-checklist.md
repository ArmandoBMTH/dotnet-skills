# Security checklist (ASVS 5.0, .NET 10)

**Feature**: <name> · **Target level**: <L1 | L2 | L3> · **Reviewed by**: <role> · **Date**: <yyyy-mm-dd>

Mark each item with evidence (test, configuration file or justification). In
brackets, the ASVS 5.0 chapter and the OWASP Top 10:2025 category.

## Architecture and design [V15, A06]
- [ ] Threat model updated for this feature
- [ ] Trust boundaries identified, with validation at each one
- [ ] Critical operations with an idempotency key and explicit state transitions

## Authentication and session [V6, V7, V9, V10, A07]
- [ ] Identity / OIDC; no "homemade" custom authentication
- [ ] `PasswordHasherOptions.IterationCount` ≥ 220,000 (PBKDF2-SHA512) or Argon2id
- [ ] Lockout after failed attempts and rate limiting on login, registration and recovery
- [ ] JWT: issuer, audience, lifetime, signature and algorithms validated; short lifetime
- [ ] `HttpOnly`, `Secure`, `SameSite` cookies; security stamp renewed when credentials change

## Authorization [V8, A01, API1, API5]
- [ ] Fallback policy that requires authentication; `AllowAnonymous` only where justified
- [ ] Resource-based authorization (owner/tenant) on every access by id
- [ ] Tenant filter in queries + RLS in the database (multi-tenant)
- [ ] Tests: user A cannot access B's resources; a regular user cannot access administrative functions

## Input, output and injection [V1, V2, V4, V5, A05]
- [ ] Input DTOs without sensitive properties; strict JSON (no unknown or duplicate members)
- [ ] SQL always parameterized; no EF1003/CA2100; dynamic ordering and columns through an allowlist
- [ ] No `Html.Raw`/`MarkupString` with user data; user HTML sanitized
- [ ] System commands with `ArgumentList`; XML without DTD
- [ ] Files: allowlist, content signature, maximum size, path inside the base folder
- [ ] Outbound requests to user-supplied URLs with SSRF protection

## Cryptography and data [V11, V12, V14, A04]
- [ ] Only allowed algorithms (no MD5/SHA-1/DES/ECB/`Random` for security)
- [ ] TLS on every connection; certificate validation enabled; database with `Encrypt`/`VerifyFull`
- [ ] Secrets in a vault, outside the repository and the logs
- [ ] Sensitive data encrypted or minimized; retention defined

## Configuration and deployment [V13, V3, A02]
- [ ] Security headers, HSTS, no `Server`/`X-Powered-By`
- [ ] CORS with explicit origins; `AllowedHosts` defined; known proxies
- [ ] No developer exception page, Swagger or diagnostics exposed in production
- [ ] Limits on size, JSON depth, pagination, rate and open streams

## Supply chain [V13, A03, A08]
- [ ] NuGetAudit with no high/critical vulnerabilities; lock file versioned
- [ ] Package source mapping; permissive licenses verified
- [ ] SBOM generated; minimal, non-root and scanned base image

## Logging and errors [V16, A09, A10]
- [ ] Security events logged in a structured way and without sensitive data
- [ ] Alerts defined for attack patterns
- [ ] Global handler with generic Problem Details; no swallowed exceptions; fail closed

## Verification
- [ ] `security-scan.sh` with no high or critical findings
- [ ] Automated security tests in CI
- [ ] DAST (ZAP) in a test environment with no high findings
