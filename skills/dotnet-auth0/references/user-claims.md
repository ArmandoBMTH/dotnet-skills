# The user: claims, metadata and user records

## Contents
- [What is in the access token](#what-is-in-the-access-token)
- [Custom claims from the post-login Action](#custom-claims-from-the-post-login-action)
- [CurrentUser](#currentuser)
- [Metadata: token, database or Management API](#metadata-token-database-or-management-api)
- [Users in your database](#users-in-your-database)

## What is in the access token

| Claim | Example | Read through |
|---|---|---|
| `sub` | `auth0|6553da60a54af58e29493993`, `google-oauth2|1098…`, `{clientId}@clients` | `CurrentUser.Id` |
| `azp` (Auth0 profile) / `client_id` (RFC 9068) | The calling application | `CurrentUser.ClientId`, `ClientKind` |
| `gty` | `client-credentials`, `refresh_token`, … (Auth0 profile) | `CurrentUser.IsMachine` |
| `scope` | `openid profile email read:orders` | `CurrentUser.Scopes` |
| `permissions` | `["read:orders"]` (RBAC + "Add Permissions in the Access Token") | `CurrentUser.Permissions` |
| `org_id` | `org_9ybsU1dN2dKfDkBi` (Organizations) | `CurrentUser.OrganizationId` |
| `https://myapp.example.com/roles` | `["sales"]` (Action) | `CurrentUser.Roles` |
| `https://myapp.example.com/email`, `/name`, `/tenant_id` | Action | `Email`, `Name`, `Metadata("tenant_id")` |

- Access tokens do **not** contain the user's email, name or picture by default: those are in the ID token, which belongs
  to the client and must never be sent to the API.
- `sub` is stable per identity; the same person signing in with Google and with a password has two `sub` values unless
  the accounts are linked in Auth0.

## Custom claims from the post-login Action

`assets/auth0/post-login-action.js`:

- Namespaced claims (`https://myapp.example.com/...`): Auth0 drops private non-namespaced claims from access tokens for
  APIs and reserves names such as `roles`, `permissions`, `scope`, `azp`, `gty`, `client_id`.
- The namespace is a URL you control; it is never called. It must equal `Auth0:Authorization:ClaimsNamespace`. Auth0
  accepts `http://`, `https://` and URN namespaces; the kit requires an https URL ending in `/` (validated at startup)
  so claim names read as one owned prefix plus the claim name.
- Source of each value:

| Source | Who can change it | In the token? |
|---|---|---|
| `event.authorization.roles` | Administrators | Yes, for authorization |
| `event.user.app_metadata` | Your backend or administrators (Management API) | Yes, for values the API trusts (tenant, tier) |
| `event.user.user_metadata` | The user | Only as display data, never for authorization |
| `event.user.email` | Identity provider | Only when `email_verified` |

- Each claim enlarges every token and every request; keep the Action to identifiers and short lists (a token of a few
  KB can exceed proxy header limits).

## CurrentUser

```csharp
api.MapGet("/me", (CurrentUser user) => TypedResults.Ok(UserProfile.From(user)));

app.MapPost("/api/orders", async (
        CreateOrder order, CurrentUser user, UserAccounts accounts, OrderCommands commands, CancellationToken cancellationToken) =>
    {
        // The internal account id (found or created by sub) is what foreign keys reference.
        UserAccount owner = await accounts.GetOrCreateAsync(user, cancellationToken);
        return await commands.CreateAsync(order, ownerId: owner.Id, tenantId: user.Metadata("tenant_id"), cancellationToken);
    })
    .RequirePermission("create:orders");
```

- Minimal APIs bind it through its `BindAsync`; it is `null` only for anonymous requests (an endpoint with
  `AllowAnonymous()` declares `CurrentUser?`).
- MVC controllers and services build it with `CurrentUser.From(User, options.Value)`.
- Claims keep their token names because inbound claim mapping is off; read `sub`, never
  `ClaimTypes.NameIdentifier` ([token-validation.md](token-validation.md)).
- Identifiers from claims are trusted (the token is signed); they are not request input to validate, and they replace
  any user or tenant id the client would otherwise send (`dotnet-input-validation`).
- Display values are trusted to come from Auth0, not to be well-formed: `name` and `email` can come from the user or a
  social provider, so storing them applies the column's length limit and rendering them applies output encoding.

## Metadata: token, database or Management API

| Need | Where |
|---|---|
| Authorization (roles, permissions, tenant) | The token |
| Display name, email for notifications | The token (Action) or your database |
| Preferences, profile, addresses, anything large or changing | Your database, in the user record found by `sub` |
| Changing roles or `app_metadata` | Management API from an administrative endpoint or job, never per request |

The Management API has rate limits and adds latency: calling it in every request to read roles or metadata fails under
load. When a value must be fresh, cache it briefly (`dotnet-redis-patterns`) or read it from your database. Cache keys
use the internal account id or a hash of `sub`: `auth0|…` and `…@clients` contain characters that the key builders
of `dotnet-redis-patterns` and `dotnet-input-validation` refuse (`AppendHashed`/`AppendKeyedHash` accept any value).

## Users in your database

```csharp
public sealed class UserAccount
{
    public Guid Id { get; init; }

    // The Auth0 sub (auth0|…, google-oauth2|…): unique index, ASCII, 255 characters, case-sensitive comparison.
    public required string ExternalId { get; init; }

    public string? Email { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
}
```

- Create the record on first API call (upsert by `sub`) or from a post-login or post-registration Action that calls your
  backend; keep internal foreign keys on your own `Id`, not on `sub` (`entity-framework-core`).
- `sub` values are case-sensitive: on SQL Server give `ExternalId` a binary or case-sensitive collation
  (`UseCollation("Latin1_General_100_BIN2")`) and `IsUnicode(false)`; PostgreSQL compares text case-sensitively by
  default.
- Do not copy roles and permissions into your database: Auth0 is their source of truth, the token carries them.
- When a user is deleted in Auth0, delete or anonymize the record (a Management API log stream or a scheduled job).
