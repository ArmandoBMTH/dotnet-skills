# Sources

Consulted on 2026-12-02.

## Auth0 documentation

- Validate access tokens — https://auth0.com/docs/secure/tokens/access-tokens/validate-access-tokens
- Access token profiles (Auth0 and RFC 9068) — https://auth0.com/docs/secure/tokens/access-tokens/access-token-profiles
- Enable role-based access control for APIs — https://auth0.com/docs/get-started/apis/enable-role-based-access-control-for-apis
- Role-based access control — https://auth0.com/docs/manage-users/access-control/rbac
- Create custom claims (namespaces, restricted claims) — https://auth0.com/docs/secure/tokens/json-web-tokens/create-custom-claims
- Post-login trigger, `event` and `api` objects — https://auth0.com/docs/customize/actions/explore-triggers/signup-and-login-triggers/login-trigger
- Authorization Code Flow with PKCE — https://auth0.com/docs/get-started/authentication-and-authorization-flow/authorization-code-flow-with-pkce
- Refresh token rotation — https://auth0.com/docs/secure/tokens/refresh-tokens/refresh-token-rotation
- DPoP — https://auth0.com/docs/secure/sender-constraining/demonstrating-proof-of-possession-dpop
- ASP.NET Core Web API quickstart — https://auth0.com/docs/quickstart/backend/aspnet-core-webapi

## SDKs

- Auth0 ASP.NET Core API SDK — https://github.com/auth0/aspnetcore-api (README, options, DPoP)
- nextjs-auth0 v4 — https://github.com/auth0/nextjs-auth0 (EXAMPLES.md; `src/server/client.ts` for
  `enableAccessTokenEndpoint`, default `true`)
- Auth0.swift — https://github.com/auth0/Auth0.swift (examples: Web Auth, Credentials Manager, DPoP)
- Auth0.Android — https://github.com/auth0/Auth0.Android (examples: Web Auth configuration, Credentials Manager, DPoP)

## Standards

- RFC 6749 OAuth 2.0; RFC 7636 PKCE; RFC 8252 OAuth 2.0 for Native Apps; RFC 9068 JWT Profile for Access Tokens;
  RFC 9449 DPoP; RFC 9700 OAuth 2.0 Security Best Current Practice; OAuth 2.0 for Browser-Based Applications
  (IETF draft: backend for frontend pattern).
- OWASP API Security Top 10 2023; OWASP Top 10:2025.

## Verified by running code (.NET 10.0, SDK 1.0.2)

- The SDK's registered `JwtBearerOptions`: `MapInboundClaims = true`, XML name and role claim types, any algorithm,
  5-minute clock skew, authority `https://{Domain}`; scheme name `Auth0`.
- With the kit: claims keep their names, roles come from the namespaced claim, RS256 only, 30 s skew, fallback and
  default policies.
- 401 for missing, expired, wrong audience, wrong key, HS256 and ID tokens; 403 for missing permissions, permissions only
  in `scope`, wrong or unknown client and machine/user crossings; both token profiles.
- 401 header `Bearer error="invalid_token", error_description="The token expired at ..."` and a Problem Details body.
- `StaticConfigurationManager` is required for offline tests.
- Unknown clients and machines get 403 on an endpoint protected only by the fallback policy and on a plain
  `RequireAuthorization()` (without `SetDefaultPolicy` both got 200); an invalid claims namespace stops the host at
  startup (`OptionsValidationException`).
- `DPoPOptions` in SDK 1.0.2 (assembly documentation): modes `Allowed`, `Required`, `Disabled`; `IatOffset` 300 s and
  `Leeway` 30 s by default.
- DPoP in `Allowed` mode: bound token with proof accepted; bound token as Bearer and a proof by another key 401; a proof
  for another request 400 `invalid_dpop_proof`; no token 400 `invalid_request` with an `Error` log (SDK source:
  `DPoP/EventHandlers/MessageReceivedHandler.cs` and `ChallengeHandler.cs`).
- Fourteen mutations of the kit, each detected ([testing.md](testing.md)).
- The post-login Action passes `node --check` and a local harness with fake `event` and `api` objects.
