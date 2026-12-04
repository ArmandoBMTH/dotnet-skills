---
name: dotnet-auth0
description: Protects ASP.NET Core 10 / C# 14 APIs with Auth0 access tokens and role-based access control (RBAC) - the official Auth0.AspNetCore.Authentication.Api SDK hardened (RS256 only, no inbound claim mapping, short clock skew, deny-by-default fallback policy), validation of issuer and audience for both token profiles (azp or client_id), authorization by permissions with roles mapped to permissions until RBAC permissions are enabled, roles in a namespaced claim added by a post-login Action, separate rules for the Next.js backend for frontend (regular web app, token kept on the server), iOS and Android apps (Authorization Code with PKCE, optional DPoP) and machine-to-machine clients, reading the user and metadata from claims (CurrentUser), 401/403 with Problem Details, offline tests with locally signed tokens. Ships verified reusable code, a sample API, an Auth0 Action, client snippets, tests and an audit script. Use whenever an API validates Auth0 tokens or decides what a user, app or machine may do.
when_to_use: Trigger on "Auth0", "access token", "Auth0 JWT", "JwtBearer", "bearer token", "RBAC", "Auth0 roles", "permissions", "scopes", "authorization policy", "RequireAuthorization", "protect API", "secure endpoints", "Next.js backend for frontend", "BFF", "nextjs-auth0", "mobile login", "iOS login", "Android login", "PKCE", "DPoP", "machine to machine", "client credentials", "azp", "audience", "custom claims", "post-login Action", "user metadata", "current user".
argument-hint: "[Program.cs, endpoint, policy, Auth0 tenant setup or client question]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: OAuth 2.0 (RFC 6749), PKCE (RFC 7636), JWT access tokens (RFC 9068), DPoP (RFC 9449), OAuth 2.0 for native apps (RFC 8252), OpenID Connect
---

# Auth0 for ASP.NET Core 10 APIs

Goal: the API accepts only access tokens that Auth0 issued **for this API**, knows **which application** called (the
Next.js backend for frontend, an iOS or Android app, or a machine), knows **who the user is**, and lets each endpoint
state **what the caller must be allowed to do**, by role today and by permission tomorrow, without rewriting endpoints
in between.

Arguments received: $ARGUMENTS

## Principles

1. **One API, one audience.** Register the API in Auth0 (its identifier is the audience); every client requests tokens
   for that audience. The API validates issuer, audience, signature (RS256), lifetime ([references/token-validation.md](references/token-validation.md)).
2. **Deny by default.** The fallback policy (endpoints without authorization metadata) and the default policy (a plain
   `RequireAuthorization()` or `[Authorize]`) both require a user of a configured user application; public endpoints
   say `AllowAnonymous()`, machine endpoints say so explicitly.
3. **Authorize by permission, not by role.** Endpoints require `read:orders`, never "is admin". While Auth0 does not put
   permissions in the token, a role-to-permission map satisfies them; enabling RBAC permissions later changes
   configuration, not endpoints ([references/authorization-rbac.md](references/authorization-rbac.md)).
4. **Permissions come from the `permissions` claim, never from `scope`.** With RBAC the scope is narrowed by what the
   application requested; the permissions list everything the user may do.
5. **The client matters.** The token's `azp` (or `client_id`) says which application called; tokens from client
   applications that are not configured are refused everywhere (fallback and default policies, permissions, roles,
   client kinds), and endpoints that only the web or only the mobile apps may call say so.
6. **The token stays where it belongs.** The Next.js backend for frontend keeps tokens on the server
   ([references/web-bff-nextjs.md](references/web-bff-nextjs.md)); native apps use Authorization Code with PKCE and
   secure storage, optionally DPoP ([references/mobile-apps.md](references/mobile-apps.md)).
7. **Only what the API needs travels in the token.** Roles and a few profile values as namespaced claims from a
   post-login Action; the rest lives in your database, in a user record found by `sub` whose own id is what foreign keys
   reference ([references/user-claims.md](references/user-claims.md)).
8. **Tests never call Auth0.** Tokens signed with a local key exercise the real validation and policies
   ([references/testing.md](references/testing.md)).

## Who calls the API

| Client | Auth0 application type | Flow | Token reaches the API from | Kit kind |
|---|---|---|---|---|
| Next.js web app | Regular Web Application (confidential) | Authorization Code (server), refresh tokens | The Next.js server (route handlers, server actions); never the browser | `WebBackendForFrontend` |
| iOS app | Native | Authorization Code + PKCE, refresh tokens | The device | `MobileApp` |
| Android app | Native | Authorization Code + PKCE, refresh tokens | The device | `MobileApp` |
| Backend service | Machine to Machine | Client Credentials | The service; no user | `MachineToMachine` |

## Workflow

- [ ] 1. **Tenant**: create the API (identifier, RS256, RBAC on), the applications above, roles, permissions and the
      post-login Action `assets/auth0/post-login-action.js` ([references/auth0-setup.md](references/auth0-setup.md)).
- [ ] 2. **Install the kit**: `bash ${CLAUDE_SKILL_DIR}/scripts/install-auth0-kit.sh <project> <namespace>`.
- [ ] 3. **Configure**: `Auth0:Domain`, `Auth0:Audience`, `Auth0:Authorization:ClaimsNamespace`, the client
      identifiers in `Clients`, and `RolePermissions` while roles are the source of truth.
- [ ] 4. **Register**: `builder.Services.AddAuth0Api(builder.Configuration.GetSection("Auth0"))` after any other
      code that sets a fallback or default policy (`AddSecurityBaseline` of `dotnet-owasp-security`: the last one wins),
      then `UseAuthentication()` and `UseAuthorization()` (already called by `UseSecurityBaseline`; not twice).
- [ ] 5. **Endpoints**: group by client (`RequireClient(...)`), require permissions (`RequirePermission("read:orders")`),
      bind `CurrentUser` for the user and metadata; resource ownership checks in the handler.
- [ ] 6. **Clients**: Next.js with `@auth0/nextjs-auth0` (server-side tokens), iOS and Android with the Auth0 SDKs
      ([references/web-bff-nextjs.md](references/web-bff-nextjs.md), [references/mobile-apps.md](references/mobile-apps.md)).
- [ ] 7. **Tests**: `assets/tests` patterns with locally signed tokens.
- [ ] 8. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-auth0.sh <path>`.

## Example

```csharp
builder.Services.AddAuth0Api(builder.Configuration.GetSection("Auth0"));
builder.Services.AddHealthChecks();
// ...
app.UseAuthentication();
app.UseAuthorization();

// Probes as in dotnet-resilience: the orchestrator calls them without a token.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

RouteGroupBuilder api = app.MapGroup("/api").RequireClient(ApiClientKind.WebBackendForFrontend, ApiClientKind.MobileApp);
api.MapGet("/me", (CurrentUser user) => TypedResults.Ok(UserProfile.From(user)));
api.MapGet("/orders", (CurrentUser user, OrderQueries orders) => orders.ForUserAsync(user.Id))
    .RequirePermission("read:orders");

app.MapGroup("/api/mobile").RequireClient(ApiClientKind.MobileApp)
    .MapPost("/devices", (RegisterDevice device, CurrentUser user) => TypedResults.NoContent());
```

```json
"Auth0": {
  "Domain": "your-tenant.us.auth0.com",
  "Audience": "https://api.example.com",
  "Authorization": {
    "ClaimsNamespace": "https://myapp.example.com/",
    "Clients": { "NEXTJS_BFF_CLIENT_ID": "WebBackendForFrontend", "IOS_APP_CLIENT_ID": "MobileApp", "ANDROID_APP_CLIENT_ID": "MobileApp" },
    "RolePermissions": { "admin": [ "read:orders", "create:orders" ], "viewer": [ "read:orders" ] }
  }
}
```

## What the kit changes from the SDK defaults (verified)

| Setting | SDK default | Kit |
|---|---|---|
| Inbound claim mapping | On: `sub` becomes a long XML claim type | Off: claims keep their token names |
| Name and role claim | XML claim types | `sub`; the namespaced roles claim |
| Signing algorithms | Any the key supports | RS256 only |
| Clock skew | 5 minutes | 30 seconds |
| Endpoints without a policy, plain `RequireAuthorization()` | Anonymous; any authenticated caller | A user of a configured user application (fallback and default policies) |

## What not to do

- Accept ID tokens, tokens for another audience, or decode tokens without validating them.
- Authorize with the `scope` claim, or with a plain `roles` claim (Auth0 reserves it and drops it).
- Hard-code "admin" checks inside handlers; check permissions, and ownership of the resource.
- Expose the access token to the browser from the Next.js app (`enableAccessTokenEndpoint`), or put tokens in URLs.
- Call the Auth0 Management API on every request to read roles or metadata (rate limits); put them in the token.
- Ship client secrets in mobile apps; use the implicit flow; store tokens outside the Keychain or Keystore.
- Let machine tokens reach user endpoints, or user tokens reach machine endpoints.
- Log access tokens or personal claims; log `sub` and the trace id.

## Related skills

- `dotnet-owasp-security`: authentication and access control (A01, A07), CORS, rate limiting, secure cookies on the BFF;
  register `AddAuth0Api` after `AddSecurityBaseline` so the kit's fallback policy is the one kept.
- `dotnet-problem-details`: 401 and 403 responses with `WWW-Authenticate` and Problem Details.
- `csharp-result-pattern`: resource ownership failures as `NotFound` errors inside handlers.
- `dotnet-input-validation`: request bodies after authorization; identifiers from claims are not input, but display
  values (`name`, `email`) still get length limits and output encoding.
- `dotnet-opentelemetry`: logs with `sub` and trace ids, never tokens or emails.
- `dotnet-testing`: what to test and how (its `TestAuthHandler` emits other claim names: use `Auth0TestTokens` with the
  kit); `csharp-coding-standards`: conventions of the kit.
- `entity-framework-core`: the user record with the Auth0 `sub` as a unique external id; foreign keys on its own id.
- `dotnet-server-sent-events`: streams behind the same tokens, through the Next.js server for the browser; the user id
  is `sub` (inbound claim mapping is off), and stream lifetimes stay close to the token lifetime.
- `dotnet-redis-patterns`: short caches for user data that must be fresher than the token, keyed by the internal user
  id or a hash of `sub` (`auth0|…` is not a valid key segment).
- `dotnet-resilience`: outbound calls with timeouts and retries; 401 and 403 are never retried, and a token handler
  added to a client runs outside its resilience pipeline.
- `dotnet-clean-architecture`: the authentication building block and the web and mobile audiences of a modular monolith.

## References

- [references/auth0-setup.md](references/auth0-setup.md) — API, applications, roles, permissions, token profiles, Actions, Organizations.
- [references/token-validation.md](references/token-validation.md) — what the API validates, SDK defaults and hardening, keys, DPoP modes and verified responses.
- [references/authorization-rbac.md](references/authorization-rbac.md) — permissions, roles, migration, clients, machines, ownership, 401 and 403.
- [references/web-bff-nextjs.md](references/web-bff-nextjs.md) — Next.js backend for frontend with `@auth0/nextjs-auth0` v4.
- [references/mobile-apps.md](references/mobile-apps.md) — iOS and Android with Auth0.swift and Auth0.Android, PKCE, storage, DPoP.
- [references/user-claims.md](references/user-claims.md) — claims in the token, the post-login Action, `CurrentUser`, metadata, user records.
- [references/security.md](references/security.md) — threats and controls specific to tokens and clients.
- [references/testing.md](references/testing.md) — offline tokens, what to test, verified behavior.
- [references/libraries.md](references/libraries.md) — packages, versions and licenses.
- [references/sources.md](references/sources.md) — documentation consulted and behavior verified by running code.

## Scripts and assets

| Path | Purpose |
|---|---|
| `scripts/install-auth0-kit.sh <dest> <ns> [--tests] [--force]` | Copies the kit with your namespace; with `--tests`, `CurrentUserTests` and the `Auth0TestTokens` token builder |
| `scripts/audit-auth0.sh <path> [--strict]` | Finds disabled or replaced validation, scope-based authorization, plain `roles` claims, tokens in URLs or in the browser, Management API calls per request and other risks (rules AUTH001–AUTH012; exit code 1 only with `--strict`, as in the other audits) |
| `assets/code` | `AddAuth0Api`, `Auth0AuthorizationOptions`, `CurrentUser`, `ApiClientKind`, `Auth0ClaimTypes`, `Authorization/` (permission, client kind and machine scope requirements and endpoint conventions) |
| `assets/sample` | An orders API with endpoints for any user app, the web BFF only, the mobile apps only, a role, and machines |
| `assets/auth0/post-login-action.js` | The post-login Action that adds roles and profile claims |
| `assets/tests` | xUnit v3 tests with locally signed Auth0-shaped tokens, including DPoP-bound tokens and proofs |
