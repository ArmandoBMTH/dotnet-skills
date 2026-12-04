# Testing

## Contents
- [Offline tokens](#offline-tokens)
- [What to test](#what-to-test)
- [What not to test](#what-not-to-test)
- [Verified behavior](#verified-behavior)

## Offline tokens

Tests never call Auth0: a local RSA key signs Auth0-shaped tokens, and the API's JwtBearer options are pointed at that
key, so the **real** validation (issuer, audience, signature, algorithm, lifetime) and the real policies run.

| File (`assets/tests`) | Role |
|---|---|
| `Auth0TestTokens.cs` | Builds tokens: users (Auth0 or RFC 9068 profile, permissions, roles, scope, client, lifetime, key), machines, ID tokens, tokens signed by another key or with HS256 |
| `Auth0ApiFactory.cs` | `WebApplicationFactory<Program>` with test configuration; `PostConfigure<JwtBearerOptions>("Auth0")` sets `Configuration` and a `StaticConfigurationManager` with the local key |
| `Auth0AuthorizationTests.cs` | HTTP tests of the sample: 401/403/200 per token, permission, role, client and machine; fallback and default policies; only the `/health/live` and `/health/ready` probes allow anonymous callers; invalid bodies get 400 |
| `CurrentUserTests.cs` | Unit tests of claim reading and of the permission handler, independent of the sample |
| `StartupValidationTests.cs` | An invalid `ClaimsNamespace` stops the application at startup |
| `DPoPTests.cs` | DPoP-bound tokens and proofs (`Auth0TestTokens.DPoPBoundUser`, `DPoPProof`) against the sample with `Auth0:DPoP:Mode = Allowed` (`DPoPAllowedApiFactory`) |

```csharp
builder.ConfigureTestServices(services =>
    services.PostConfigure<JwtBearerOptions>("Auth0", options =>
    {
        OpenIdConnectConfiguration configuration = new() { Issuer = Auth0TestTokens.Issuer };
        configuration.SigningKeys.Add(Auth0TestTokens.SigningKey);
        options.Configuration = configuration;
        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
    }));
```

Setting only `Configuration` and clearing `ConfigurationManager` does not work: the handler then has no keys and every
token gets 401 (verified). Replacing the whole authentication scheme with a fake handler skips exactly what these tests
must cover (the kit changes the validation defaults). For feature tests of an application protected by the kit, use
the same factory and `Auth0TestTokens` (one line per user: `Auth0TestTokens.User(permissions: [...])`). The
`TestAuthHandler` of `dotnet-testing` does not fit as it ships: it emits `ClaimTypes.NameIdentifier` and
`ClaimTypes.Role`, while the kit's policies and `CurrentUser` read `sub`, `azp`, `permissions` and the namespaced roles
claim, so every request would get 403.

## What to test

| Test | Why |
|---|---|
| No token → 401 with `WWW-Authenticate: Bearer` | The fallback policy and the challenge |
| Unknown client and machine → 403 on an endpoint without policy and on a plain `RequireAuthorization()` | Fallback and default policies |
| Only the expected endpoints carry `IAllowAnonymous` | A forgotten `AllowAnonymous()` (`dotnet-testing`) |
| ID token, other audience, other key, HS256, expired beyond the skew → 401 | Validation was not weakened |
| Each endpoint group: the allowed client succeeds, another client gets 403, an unknown client gets 403 (also where only the fallback policy applies) | Client separation |
| A permission in `permissions` succeeds; the same value only in `scope` gets 403 | Scope is not authorization |
| A role mapped to permissions succeeds; an unmapped role gets 403 | The transition map |
| Machine token on a user endpoint → 403; user token on a machine endpoint → 403 | Callers do not cross |
| `/me` returns the claims read by `CurrentUser` | Inbound claim mapping stays off |
| RFC 9068 token (`client_id`) is accepted with the right kind | Both token profiles |
| With DPoP enabled: bound token + proof succeeds, bound token as `Bearer` and a proof by another key are refused | Sender constraint works with the kit's hardening |
| A resource of another user → 404 | Ownership, in the feature's own tests |

One test per rule; endpoints that only repeat a convention already covered need no new authorization test.

## What not to test

- Auth0 itself (login pages, Actions runtime, token issuance): covered by Auth0; test the Action with a small harness
  that calls `onExecutePostLogin` with a fake `event` and `api` if it has logic.
- The JwtBearer handler's internals or the SDK's options one by one: test behavior through HTTP.
- Real tokens from a tenant in CI: slow, rate-limited and secret-bearing; keep at most a manual smoke test.

## Verified behavior

The kit's tests (48) pass on .NET 10 with the SDK 1.0.2 and JwtBearer 10.0.15. Each of these mutations of the kit made
at least one test fail:

| Mutation | Detected by |
|---|---|
| Inbound claim mapping on | `/me` profile |
| Default role claim type | Admin role endpoint |
| Default 5-minute clock skew | Token expired 2 minutes ago |
| Fallback policy removed | Endpoint without policy |
| Permissions read from `scope` | Permission only in scope |
| Role-to-permission map ignored | Viewer reads orders |
| Unknown clients treated as known | Unknown client |
| Machines satisfy user permissions | Permission handler unit test |
| `client_id` ignored | RFC 9068 tests |
| DPoP configuration ignored by `AddAuth0Api` | DPoP tests |
| Fallback policy accepts clients that are not configured | Unknown client on an endpoint without other policies |
| Options not validated at startup | Invalid claims namespace |
| Default policy not set (plain `RequireAuthorization()` accepts any token) | Unknown client and machine on `/api/announcements` |
| Machines counted as user applications | Machine token on endpoints without a client-specific policy |

A rejected token's 401 carries `WWW-Authenticate: Bearer error="invalid_token", error_description="The token expired at
'...'"` and, with `AddProblemDetails()` and `UseStatusCodePages()`, an `application/problem+json` body with `traceId`.
