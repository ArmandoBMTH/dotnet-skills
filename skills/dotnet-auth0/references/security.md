# Security

## Contents
- [Threats and controls](#threats-and-controls)
- [Secrets and configuration](#secrets-and-configuration)
- [Logging](#logging)
- [CORS, cookies and headers](#cors-cookies-and-headers)
- [Audit rules](#audit-rules)

## Threats and controls

| Threat | Control | Where |
|---|---|---|
| Token for another API or an ID token used against this API | Audience and issuer validation | SDK |
| Forged token (`alg: none`, HS256 with the public key as secret) | Signature with JWKS keys, RS256 only | SDK + kit |
| Expired token accepted for minutes | 30 s clock skew | Kit |
| Endpoint added without authorization, or with a plain `RequireAuthorization()` | Fallback and default policies: a user of a configured user application | Kit |
| Privilege escalation through `scope` | Authorize with `permissions`, never `scope` | Kit |
| Roles claim ignored or spoofed | Namespaced roles claim set only by the Action | Action + kit |
| Web token used from a mobile app or vice versa | `RequireClient` by `azp` / `client_id` | Kit |
| Machine credentials used on user endpoints | Machines never satisfy permissions or user client kinds | Kit |
| Broken object level authorization (another user's resource) | Ownership filter in the query; 404 | Handler |
| Token theft from the browser | Token kept in the Next.js server; `enableAccessTokenEndpoint: false` | BFF |
| Token theft from a device | Keychain / Keystore; optional DPoP | Apps |
| Token in URLs, logs, referrers | Only the `Authorization` header | Everywhere |
| Stale permissions after a role change | Short access token lifetime; forced refresh | Auth0 + clients |
| Refresh token replay | Rotation with reuse detection; overlap period for parallel requests | Auth0 |

These map to OWASP API Security Top 10 2023 API1 (object level), API2 (authentication), API5 (function level) and
OWASP Top 10:2025 A01 and A07 (`dotnet-owasp-security`).

## Secrets and configuration

- The API needs **no secret**: it validates with Auth0's public keys. `Auth0:Domain` and `Auth0:Audience` are plain
  configuration.
- Client credentials exist only for the Next.js server and machine clients: environment variables or a secret store,
  never in source control, `appsettings.json` or mobile apps. Prefer Private Key JWT (`private_key_jwt`) client
  authentication where the client's SDK supports it: no shared secret travels or needs rotating.
- Machine-to-machine clients get only the scopes they need, one client per service; rotate their credentials.
- `RequireHttpsMetadata` stays `true`; the authority is always `https://`.

## Logging

- Never log access tokens, refresh tokens, `Authorization` headers or full claim sets.
- Log `sub`, the client identifier and the trace id; emails and names are personal data (`dotnet-opentelemetry`).
- JwtBearer logs the reason for each failed validation at `Information` (`AuthenticationScheme: Auth0 was not
  authenticated. Failure message: ...`) under `Microsoft.AspNetCore.Authentication`: keep that category at
  `Information` to diagnose 401s, even when `Microsoft.AspNetCore` is at `Warning` (`dotnet-opentelemetry`; the
  sample's `appsettings.json` does this). `IdentityModelEventSource.ShowPII` stays `false` outside local debugging.

## CORS, cookies and headers

- The .NET API is called by the Next.js server and by native apps: neither needs CORS. Enable CORS only if a browser
  calls the API directly, with explicit origins, never `AllowAnyOrigin` with credentials.
- The API does not use cookies; the session cookie belongs to the Next.js app (`HttpOnly`, `Secure`, `SameSite=Lax`).
- 401 responses carry `WWW-Authenticate: Bearer` (with `error="invalid_token"` when a token was rejected). JwtBearer's
  `IncludeErrorDetails` (default `true`) adds an `error_description` such as "The token expired at ..."; set it to
  `false` in `configureJwtBearer` if the reason must not be revealed.
- 403 responses carry no `WWW-Authenticate` header (ASP.NET Core's default). RFC 6750 allows
  `Bearer error="insufficient_scope"` there; the kit does not add it, because the missing permission is not something
  the client can request (under RBAC the user's permissions decide), and the Problem Details body already says 403.
- Rate limit per user (`sub`) for authenticated endpoints and per IP for anonymous ones (`dotnet-owasp-security`).

## Audit rules

`scripts/audit-auth0.sh <path> [--strict]` scans C#, `appsettings*.json`, `.env*` files, Actions and Next.js files.
As in the other skills' audits, the exit code is 1 only with `--strict` and at least one error or warning; incorrect
usage or a missing path exits with 2. Suppress a finding with `audit-auth0: ignore AUTHnnn` on the line or the line
above. AUTH002, AUTH007 (secrets and JWT literals in code) and AUTH010 skip test files (a folder named `test`/`tests`,
or a file ending in `Tests`, `.test` or `.spec`):

| Rule | Finds | Severity |
|---|---|---|
| AUTH001 | `ValidateIssuer`, `ValidateAudience`, `ValidateLifetime` or `ValidateIssuerSigningKey` set to `false`; `RequireSignedTokens`, `RequireExpirationTime` or `RequireHttpsMetadata` set to `false`; custom `SignatureValidator`, `IssuerSigningKeyValidator`, `IssuerValidator`, `AudienceValidator`, `LifetimeValidator` or `TokenReplayValidator`; `ValidAlgorithms` with `HS…` or `none` | Error |
| AUTH002 | Tokens read without validation (`ReadJwtToken`, `ReadJsonWebToken`, `ReadToken`, manual base64 or base64url decoding of a token) | Error |
| AUTH003 | Authorization from the `scope` claim (`HasClaim("scope", …)`, `RequireClaim("scope", …)`, `RequireClaim(Auth0ClaimTypes.Scope, …)`) outside machine requirements | Warning |
| AUTH004 | A plain `"roles"` claim type in C# code of an Auth0 project (the file or its project mentions Auth0; other identity providers use `roles`), or `setCustomClaim('roles'` in an Action | Error |
| AUTH005 | Access tokens in URLs (`access_token=` in a query string, in C# or JavaScript; `Query["access_token"]`) | Error |
| AUTH006 | `ClockSkew` greater than 1 minute, or `TimeSpan.MaxValue` | Warning |
| AUTH007 | Hard-coded client secrets or JWTs in source or `appsettings*.json`; secrets or tokens in `NEXT_PUBLIC_` variables (code and `.env*` files) | Error |
| AUTH008 | Calls to the Auth0 Management API (`/api/v2/`, `ManagementApiClient`) inside endpoints or middleware; an administrative endpoint that changes roles or `app_metadata` is the expected exception: suppress it there | Warning |
| AUTH009 | `http://` Auth0 authority or domain | Error |
| AUTH010 | Role checks inside code (`IsInRole("…")`, `HasClaim(... roles ...)`) instead of endpoint permissions; `[Authorize(Roles = ...)]` as info | Warning |
| AUTH011 | `new Auth0Client(...)` without `enableAccessTokenEndpoint: false`; `getAccessToken()` in a `"use client"` file | Warning |
| AUTH012 | `MapInboundClaims = true` or `DefaultMapInboundClaims = true`: the kit's claim types (`sub`, `permissions`, the namespaced roles claim) stop matching | Warning |
