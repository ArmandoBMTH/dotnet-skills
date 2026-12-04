# ASP.NET Core 10: security controls

Ready-to-use baseline: [../assets/code/SecurityBaseline.cs](../assets/code/SecurityBaseline.cs)
and [../assets/code/SecurityHeadersMiddleware.cs](../assets/code/SecurityHeadersMiddleware.cs).

## Contents
- [Authentication](#authentication)
- [JWT Bearer](#jwt-bearer)
- [Cookies and session](#cookies-and-session)
- [Authorization](#authorization)
- [Input validation in the API](#input-validation-in-the-api)
- [Headers, HTTPS and CORS](#headers-https-and-cors)
- [CSRF](#csrf)
- [Limits and abuse](#limits-and-abuse)
- [Secure host configuration](#secure-host-configuration)
- [Redirects](#redirects)

## Authentication

| Scenario | Recommendation |
|---|---|
| Your own users | ASP.NET Core Identity (PBKDF2 hashing, lockout, confirmation, MFA, **passkeys in .NET 10**) |
| SSO / enterprises / third-party APIs | OpenID Connect with an identity provider; the API validates JWTs |
| Service to service | OAuth 2 client credentials or managed identities; never shared users |

Identity configuration aligned with OWASP (.NET Security and Password Storage Cheat Sheets):

```csharp
public static class IdentityHardening
{
    public static IServiceCollection AddIdentityHardening(this IServiceCollection services)
    {
        services.Configure<IdentityOptions>(options =>
        {
            // Length instead of composition rules (NIST SP 800-63B; OWASP .NET Cheat Sheet).
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = false;
            options.Password.RequireLowercase = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireNonAlphanumeric = false;

            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedAccount = true;
        });

        // .NET 10: PBKDF2-HMAC-SHA512 with 100,000 iterations by default (verified);
        // OWASP recommends 220,000 for SHA-512. Old hashes are recomputed at sign-in.
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 220_000);
        return services;
    }
}
```

- `SignInManager.PasswordSignInAsync(..., lockoutOnFailure: true)`: without this, lockout is not applied.
- Call `UserManager.UpdateSecurityStampAsync(user)` after changing the password, email or MFA:
  it invalidates existing sessions.
- **Passkeys (.NET 10)**: WebAuthn/FIDO2 in Identity with Identity schema version 3. Requirements
  according to the documentation: HTTPS + HSTS; set the *relying party* domain explicitly (do not
  derive it from the `Host` header); limit the number of passkeys per account and the length of the
  name; offer a recovery method. It does not validate attestation by default and does not count
  as a second factor.
- Sign-in, registration and recovery endpoints: strict limiter
  (`RequireRateLimiting(SecurityBaseline.StrictAuthPolicy)`) and messages that do not reveal whether the
  account exists.

## JWT Bearer

Package: `Microsoft.AspNetCore.Authentication.JwtBearer` 10.x (MIT).

Never accept access tokens in the query string (logs, browser history, `Referer`); for a browser `EventSource`, which
cannot set headers, use the session cookie or a single-use ticket (`dotnet-server-sent-events`).

```csharp
public static class JwtHardening
{
    public static AuthenticationBuilder AddHardenedJwtBearer(this IServiceCollection services, IConfiguration configuration) =>
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // OIDC discovery: issuer and keys.
                options.Authority = configuration["Auth:Authority"];
                options.Audience = configuration["Auth:Audience"];
                options.RequireHttpsMetadata = true;

                // Claims keep their original name (sub, roles).
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256],

                    // Without claim mapping, User.Identity.Name reads "sub" only if told so; the per-user rate
                    // limiter of the baseline partitions by it (otherwise every caller falls back to its IP).
                    NameClaimType = "sub",
                    RoleClaimType = "roles",
                };
            });
}
```

- Never `ValidateIssuer/Audience/Lifetime/IssuerSigningKey = false` or `RequireHttpsMetadata = false`
  outside of tests (the skill's scanner detects it).
- Short-lived access tokens (5–15 min) and rotating *refresh tokens* stored on the
  server side; revoke them when credentials change.
- Do not put sensitive data in the JWT: anyone can read its contents (it is only signed).
- Pin the valid algorithms (avoids `none` and algorithm confusion).
- With Auth0 as the identity provider, `dotnet-auth0` applies these rules through Auth0's SDK
  (RS256 only, no inbound claim mapping) and adds permission-based authorization. Its clock skew is
  30 seconds; the 1 minute above is the upper limit, not a different recommendation.

## Cookies and session

```csharp
public static class CookieHardening
{
    public static IServiceCollection AddCookieHardening(this IServiceCollection services) =>
        services.ConfigureApplicationCookie(cookie =>
        {
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;

            // Strict if there are no cross-site flows.
            cookie.Cookie.SameSite = SameSiteMode.Lax;

            // __Host- prefix: Secure, no Domain, Path=/.
            cookie.Cookie.Name = "__Host-session";
            cookie.ExpireTimeSpan = TimeSpan.FromHours(8);
            cookie.SlidingExpiration = true;
        });
}
```

- In .NET 10, cookie-authenticated APIs respond **401/403** instead of redirecting to the
  login page (endpoints with `IApiEndpointMetadata`).
- Do not store in the cookie or in `Session` any data that must not leave the server.

## Authorization

Rule: **deny by default** and authorize explicitly.

1. A fallback policy that requires an authenticated user (`SecurityBaseline`); `[AllowAnonymous]` /
   `.AllowAnonymous()` only on reviewed public endpoints.
2. Per-function policies for privileged operations (API5).
3. **Resource-based** authorization on every access by identifier (API1/BOLA, CWE-639):

```csharp
public sealed record OwnedResource(Guid OwnerId);

public sealed class ResourceOwnerRequirement : IAuthorizationRequirement;

public sealed class ResourceOwnerHandler : AuthorizationHandler<ResourceOwnerRequirement, OwnedResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ResourceOwnerRequirement requirement, OwnedResource resource)
    {
        // Only for providers whose sub is the internal GUID; with Auth0 (auth0|…) compare internal user ids (dotnet-auth0).
        string? subject = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(subject, out Guid userId) && userId == resource.OwnerId)
        {
            context.Succeed(requirement);
        }

        // No Succeed = denied (fail closed).
        return Task.CompletedTask;
    }
}

public sealed record DocumentView(Guid Id, Guid OwnerId, string Title);

public interface IDocumentReader
{
    Task<DocumentView?> FindAsync(Guid id, CancellationToken cancellationToken);
}

public static class SecureDocumentEndpoints
{
    public const string OwnerPolicy = "resource-owner";

    public static IServiceCollection AddResourceAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, ResourceOwnerHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(OwnerPolicy, policy => policy.AddRequirements(new ResourceOwnerRequirement()));
        return services;
    }

    public static IEndpointRouteBuilder MapSecureDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/documents/{id}", async (
            Guid id, IDocumentReader reader, IAuthorizationService authorization, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            DocumentView? document = await reader.FindAsync(id, cancellationToken);
            if (document is null)
            {
                return Results.NotFound();
            }

            AuthorizationResult result = await authorization.AuthorizeAsync(user, new OwnedResource(document.OwnerId), OwnerPolicy);
            // 404 also when it is not theirs: does not reveal that the resource exists.
            return result.Succeeded ? Results.Ok(document) : Results.NotFound();
        });
        return app;
    }
}
```

Better still: filter by owner/tenant **in the query** (see
[data-access-efcore.md](data-access-efcore.md#data-access-control)) and use
resource-based authorization as a second barrier.

## Input validation in the API

- **.NET 10**: `builder.Services.AddValidation()` validates DataAnnotations in Minimal APIs
  (query, headers and body) and responds with 400. It does not reject unknown JSON properties: for
  that, use `UnmappedMemberHandling = Disallow` (included in `SecurityBaseline`).
- **Strict JSON (.NET 10)**: `AllowDuplicateProperties = false` avoids ambiguity between
  components that read the same JSON. `JsonSerializerOptions.Strict` groups these options but
  uses PascalCase, case-sensitive member names: it is not for camel-case APIs, so set the options
  one by one as `SecurityBaseline` does.
- **Strict JSON for controllers**: `ConfigureHttpJsonOptions` only applies to Minimal APIs; MVC
  controllers need the same settings in `AddControllers().AddJsonOptions(...)` (see the
  `dotnet-input-validation` skill).
- **Input and output DTOs**: never bind or return EF entities (API3, *mass assignment*).
- **JSON Patch**: validate the allowed operations and paths before `ApplyTo`; apply it to a DTO
  with only editable properties.

## Headers, HTTPS and CORS

| Control | Configuration |
|---|---|
| Security headers | `SecurityHeadersMiddleware`: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, COOP/CORP, CSP, `Cache-Control: no-store` on authenticated responses |
| Do not use | `X-XSS-Protection` (OWASP: do not send it or set it to 0), Expect-CT, HPKP |
| `Server` / `X-Powered-By` | `KestrelServerOptions.AddServerHeader = false` and remove `X-Powered-By` |
| HSTS | `UseHsts()` outside development (`max-age` ≥ 1 year); `preload` only after reading its implications |
| HTTPS | Web apps: `UseHttpsRedirection()`; **APIs**: do not redirect, only listen on HTTPS or reject HTTP at the proxy |
| CORS | Explicit origins; never `AllowAnyOrigin()` with credentials |

```csharp
public static class CorsHardening
{
    public const string FrontendPolicy = "frontend";

    public static IServiceCollection AddStrictCors(this IServiceCollection services, IConfiguration configuration) =>
        services.AddCors(cors => cors.AddPolicy(FrontendPolicy, policy => policy
            .WithOrigins(configuration.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [])
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            // traceparent and tracestate: browsers that start traces (dotnet-opentelemetry); Idempotency-Key and
            // If-Match: retried writes and optimistic concurrency (dotnet-input-validation, dotnet-resilience);
            // Last-Event-ID: resuming event streams (dotnet-server-sent-events).
            .WithHeaders("Content-Type", "Authorization", "traceparent", "tracestate", "Idempotency-Key", "If-Match", "Last-Event-ID")
            // Retry-After: clients back off after 429 and 503; ETag: the version for the next If-Match.
            .WithExposedHeaders("Server-Timing", "Retry-After", "ETag")
            .AllowCredentials()
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));
}
```

## CSRF

- It applies when authentication travels in **cookies** (the browser sends them on its own).
- Razor Pages validates it by default; MVC: global `AutoValidateAntiforgeryTokenAttribute`;
  Minimal APIs with forms: `app.UseAntiforgery()` (included in the baseline).
- Never change state with `GET`. Do not use `IgnoreAntiforgeryToken` / `DisableAntiforgery()`
  to "let a request through".
- APIs with `Authorization: Bearer` are not vulnerable to classic CSRF (there is no ambient credential).

## Limits and abuse

| Risk | Control |
|---|---|
| Brute force / *credential stuffing* | Strict limiter on authentication + Identity lockout |
| Excessive consumption (API4) | Global `AddRateLimiter` per user/IP; 429 responses |
| Long-lived streams (server-sent events) | Concurrency limiter per user with `QueueLimit = 0`, `MaxConcurrentConnections`, maximum lifetime; a fixed-window limiter does not cap open streams (`dotnet-server-sent-events`) |
| Huge bodies | Small global `MaxRequestBodySize`; a larger `[RequestSizeLimit]` only on file uploads |
| Forms | `FormOptions.MultipartBodyLengthLimit`, `ValueCountLimit` |
| Deep JSON | `MaxDepth` (32 in the baseline) |
| Listings | Maximum page size on the server ([data-access-efcore.md](data-access-efcore.md#limits-and-denial-of-service)) |
| Business flows (API6) | Per-action limits (submissions, purchases, invitations) and detection of anomalous patterns |

## Secure host configuration

- `AllowedHosts` with the real names (not `*`): prevents `Host` header attacks. Orchestrator probes send the pod
  address as `Host` and would get 400: give them an allowed host (Kubernetes `httpGet.httpHeaders` with `Host`) or
  serve them on an internal port (`dotnet-resilience`, health probes).
- Behind a proxy: `UseForwardedHeaders` trusting **only** `KnownProxies`/known networks.
- `UseExceptionHandler` + Problem Details in every environment, so the same handlers (the 503 of `dotnet-resilience`,
  the catch-all of `dotnet-problem-details`) run in development too; the developer exception page never outside
  `Development`.
- Do not publish the OpenAPI/Swagger UI or diagnostic endpoints in production, or protect them.
- Secrets outside the code and `appsettings.json` (user-secrets only in development; a secrets
  vault or orchestrator variables on servers).
- Data Protection: persist and protect the key ring (`PersistKeysTo…` + `ProtectKeysWith…`)
  when there are several instances; otherwise, cookies stop being valid after a restart.

## Redirects

Open redirects (CWE-601): use `LocalRedirect`/`Results.LocalRedirect`, validate with
`Url.IsLocalUrl` or, in .NET 10, `RedirectHttpResult.IsLocalUrl(url)`; for external destinations,
use a server-side allowlist.
