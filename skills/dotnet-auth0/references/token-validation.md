# Token validation

## Contents
- [What the API checks](#what-the-api-checks)
- [The SDK and the kit's hardening](#the-sdk-and-the-kits-hardening)
- [Signing keys and rotation](#signing-keys-and-rotation)
- [Tokens the API must reject](#tokens-the-api-must-reject)
- [DPoP](#dpop)
- [Opaque and encrypted tokens](#opaque-and-encrypted-tokens)

## What the API checks

`AddAuth0Api` uses `Auth0.AspNetCore.Authentication.Api` (Auth0's official SDK for APIs, Apache-2.0), which builds on
`Microsoft.AspNetCore.Authentication.JwtBearer` and registers the scheme `Auth0`:

| Check | Source |
|---|---|
| Signature with the tenant's RS256 keys | JWKS from `https://{Domain}/.well-known/openid-configuration` |
| `iss` equals `https://{Domain}/` | Discovery document |
| `aud` contains `Auth0:Audience` | Configuration |
| `exp` and `nbf` with 30 s of clock skew | Kit |
| Algorithm is RS256 | Kit |

## The SDK and the kit's hardening

Verified by reading the `JwtBearerOptions` the SDK 1.0.2 registers:

| Option | SDK | Kit | Reason |
|---|---|---|---|
| `MapInboundClaims` | `true` | `false` | Otherwise `sub` becomes `http://schemas.xmlsoap.org/.../nameidentifier`; claims keep their token names (verified: with mapping on, the user id was empty) |
| `NameClaimType` | XML name claim | `sub` | `User.Identity.Name` is the Auth0 user id |
| `RoleClaimType` | XML role claim | The namespaced roles claim | `IsInRole` and `RequireRole` work with the Action's roles |
| `ValidAlgorithms` | Any | `RS256` | Defense in depth against algorithm confusion |
| `ClockSkew` | 5 minutes | 30 seconds | A token expired 2 minutes ago is refused (verified; accepted with the default) |
| Fallback and default policies | None; authenticated user | A user of a configured user application (not a machine) | Endpoints without metadata and plain `RequireAuthorization()` are protected the same way; machine endpoints opt in with `RequireClient(MachineToMachine)` |

`configureJwtBearer` adjusts the existing `TokenValidationParameters` instead of replacing them, so the audience and
issuer the SDK configured stay in place.

## Signing keys and rotation

- JwtBearer downloads the discovery document and the keys on first use and caches them; when a token arrives with an
  unknown key id it refreshes them (rate-limited), so Auth0 key rotation needs no restart.
- The API therefore needs outbound HTTPS to the Auth0 domain from the first authenticated request of each instance; `RequireHttpsMetadata` stays
  `true`.
- Signing key rotation in Auth0 (Settings → Signing Keys): rotate, wait for clients to obtain new tokens, then revoke the
  previous key.

## Tokens the API must reject

Verified with locally signed tokens:

| Token | Result |
|---|---|
| ID token (audience is the client id) | 401 |
| Access token for another API (audience) | 401 |
| Expired more than 30 s ago | 401 |
| Signed by another key with the same key id | 401 |
| HS256 with a shared secret | 401 |
| No token | 401 with `WWW-Authenticate: Bearer` |
| Valid token, missing permission, wrong client kind or a machine on a user endpoint | 403 |

401 means "who are you?" (no or bad token); 403 means "you may not". With `AddProblemDetails()` and
`UseStatusCodePages()` both carry a Problem Details body for clients that accept JSON (`dotnet-problem-details`).

## DPoP

DPoP (RFC 9449) binds a token to a key pair held by the client, so a stolen token is useless without the key. Auth0
supports it for native apps (check availability for your plan); the iOS and Android SDKs enable it with `useDPoP()`
([mobile-apps.md](mobile-apps.md#dpop)). The Next.js server is a confidential client: bearer tokens over TLS between
servers are usual; nextjs-auth0 can also send DPoP (`useDPoP: true` with a key pair) when the API must require it.

`AddAuth0Api` enables the SDK's DPoP support when given a configuration delegate; the sample takes the mode from
configuration so it can be rolled out per environment:

```csharp
// Allowed first, Required once every client sends DPoP.
DPoPModes? dpopMode = builder.Configuration.GetValue<DPoPModes?>("Auth0:DPoP:Mode");
builder.Services.AddAuth0Api(
    builder.Configuration.GetSection("Auth0"),
    dpopMode is { } mode and not DPoPModes.Disabled ? dpop => dpop.Mode = mode : null);
```

| Mode | Accepts | When |
|---|---|---|
| Not configured (kit default), or `Disabled` | Bearer tokens | No client uses DPoP; the sample treats `Disabled` as not configured |
| `Allowed` | Bearer and DPoP-bound tokens | While app versions without DPoP are still in use |
| `Required` | DPoP-bound tokens only | Every client sends DPoP: the Next.js server (`useDPoP` in nextjs-auth0) and machine clients included |

Verified with SDK 1.0.2 in `Allowed` mode (`assets/tests/DPoPTests.cs`):

| Request | Result |
|---|---|
| DPoP-bound token with a valid proof (`Authorization: DPoP …` + `DPoP` header) | 200 |
| Bearer token without binding | 200 (same as without DPoP) |
| DPoP-bound token sent as `Bearer` | 401, `error="invalid_token"` |
| Proof signed by another key | 401, `DPoP error="invalid_token"` |
| Proof for another method or URL | **400**, `DPoP error="invalid_dpop_proof"` |
| **No `Authorization` header** | **400**, `Bearer error="invalid_request"`, and an `Error` log entry per request |

- With DPoP enabled, a request without a token answers 400 instead of 401 (bearer-only mode answers 401). This departs
  from RFC 6750 section 3.1 and RFC 9449 section 7.1 (no credentials: 401 with a challenge and no error code); check the
  SDK's release notes before relying on it. Clients always send a token, so it mainly affects anonymous callers,
  monitors and tests; health checks stay `AllowAnonymous()`.
- The SDK logs those requests at `Error` under `Auth0.AspNetCore.Authentication.Api.DPoP`; lower that category's
  level if anonymous traffic is expected (`dotnet-opentelemetry`).
- The kit's hardening (RS256 for access tokens, no claim mapping, 30 s skew) applies to DPoP-bound tokens too; the
  proof is validated by the SDK with ES256, and its own time window comes from `DPoPOptions`: `IatOffset` (proof `iat`
  up to 300 s away, default) and `Leeway` (30 s, default), not from the access token's clock skew. Lower `IatOffset`
  only if device clocks are reliable.
- The API does not issue `DPoP-Nonce` challenges; nonces apply to Auth0's `/oauth/token` endpoint, and the mobile SDKs
  handle them.

## Opaque and encrypted tokens

- A token that is not a JWT (opaque) means the client did not request the API's audience: fix the client
  (`audience` in the authorization request), never the API.
- A JWE token (encrypted) means token encryption is enabled for the API; the kit expects signed JWTs.
