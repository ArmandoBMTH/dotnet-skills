# Authorization: permissions, roles, clients

## Contents
- [Permissions first](#permissions-first)
- [From roles to permissions without touching endpoints](#from-roles-to-permissions-without-touching-endpoints)
- [Endpoint conventions](#endpoint-conventions)
- [Which client may call](#which-client-may-call)
- [Machine-to-machine](#machine-to-machine)
- [Ownership and data access](#ownership-and-data-access)
- [Errors](#errors)

## Permissions first

| Concept | What it is | Where it lives | Use for |
|---|---|---|---|
| Permission | An action on a resource: `read:orders`, `create:orders`, `approve:requests` | Defined on the Auth0 API; `permissions` claim | **Every authorization decision** |
| Role | A named bundle of permissions: `admin`, `sales`, `viewer` | Auth0 roles; the namespaced roles claim | Assigning permissions to people; rare checks of the role itself |
| Scope | What an application asked for (narrowed to the user's permissions under RBAC) | `scope` claim | Machine clients; never user authorization |

- Name permissions `verb:resource`, lowercase; one per action that a product owner can grant separately.
- Endpoints require permissions; roles are an administrative grouping that can change without code changes.
- With RBAC enabled, `scope` is the intersection of the requested scopes and the user's permissions: an application that
  requests few scopes gets a smaller `scope`, while `permissions` lists everything the user may do. The kit authorizes
  with `permissions` (verified: a token with `read:orders` only in `scope` gets 403).

## From roles to permissions without touching endpoints

`Auth0AuthorizationOptions.RolePermissions` maps roles to permissions:

```json
"RolePermissions": {
  "admin": [ "read:orders", "create:orders", "read:dashboard" ],
  "sales": [ "read:orders", "create:orders" ],
  "viewer": [ "read:orders" ]
}
```

A user's effective permissions are the `permissions` claim **plus** the permissions of their roles (verified: a
`viewer` token without a `permissions` claim reads orders; a `guest` gets 403).

1. **Today**: roles are assigned in Auth0 and arrive through the Action's roles claim; the map grants permissions;
   endpoints already say `RequirePermission("read:orders")`.
2. **Migration**: define the same permissions on the Auth0 API, attach them to the roles, enable RBAC and "Add Permissions
   in the Access Token". Both sources agree while the map still exists.
3. **Done**: empty `RolePermissions`. No endpoint changes; only configuration.

## Endpoint conventions

| Convention | Requirement | Fails with |
|---|---|---|
| (none) | Fallback policy: a user of a configured user application | 401; 403 for an unknown client or a machine |
| `RequireAuthorization()` | Default policy: the same rule as the fallback policy | 401; 403 for an unknown client or a machine |
| `AllowAnonymous()` | None | — |
| `RequirePermission("read:orders", ...)` | Every permission, for users of a configured client (machines never satisfy it) | 403 |
| `RequireAnyRole("admin")` | One of the roles in the namespaced claim, from a configured client | 403 |
| `RequireClient(ApiClientKind.MobileApp, ...)` | The token's client is configured with one of the kinds | 403 |
| `RequireMachineScope("sync:orders")` | A machine token from a configured machine client with the scope | 403 |

Conventions combine with AND: a group with `RequireClient(...)` and an endpoint with `RequirePermission(...)` require both.
For "either permission" logic, write a custom requirement instead of combining conventions.

## Which client may call

`Auth0:Authorization:Clients` maps each Auth0 client identifier to a kind. Tokens from unlisted clients get 403 on every
endpoint: the fallback and default policies, `RequirePermission` and `RequireAnyRole` require a user of a configured
user application, `RequireClient` narrows it to specific kinds, and `RequireMachineScope` to configured machine clients
(verified: an unknown client and a machine get 403 both on an endpoint with no policy and on a plain
`RequireAuthorization()`). A named policy written by hand (`AddPolicy("...", ...)`) does not include this rule: add
`ClientKindRequirement.AnyUserClient` to it.

| Endpoint group | Convention | Example |
|---|---|---|
| Any user app | `RequireClient(WebBackendForFrontend, MobileApp)` | Profile, orders |
| Web only | `RequireClient(WebBackendForFrontend)` | Back-office dashboards |
| Mobile only | `RequireClient(MobileApp)` | Push notification devices, app version checks |
| Machines only | `RequireClient(MachineToMachine)` + `RequireMachineScope(...)` | Synchronization, batch imports |

The client kind is not a security boundary against the user: a user who extracts a token from their own mobile app can
call mobile endpoints with it. It separates **applications** (what each one is for), while permissions decide what the
**user** may do.

## Machine-to-machine

- Tokens from the Client Credentials grant have `sub = {client_id}@clients` and, in the Auth0 profile,
  `gty = client-credentials`; `CurrentUser.IsMachine` is true.
- Machines have no roles and no user permissions: `RequirePermission` never accepts them, and user endpoints refuse them
  (verified). Machine endpoints check the scopes granted to that client.
- Request and cache machine tokens until they expire (Auth0 counts and limits machine token requests).

## Ownership and data access

RBAC answers "may this user read orders?", not "may this user read **this** order?". The handler still filters by the
caller:

```csharp
api.MapGet("/orders/{id}", async Task<Results<Ok<OrderDetails>, NotFound>> (
        Guid id, CurrentUser user, OrdersDbContext db, CancellationToken cancellationToken) =>
    await db.Orders
        .Where(order => order.Id == id && order.Owner.ExternalId == user.Id)
        .Select(order => new OrderDetails(order.Id, order.Status))
        .FirstOrDefaultAsync(cancellationToken) is { } details
            ? TypedResults.Ok(details)
            : TypedResults.NotFound())
    .RequirePermission("read:orders");
```

- `OwnerId` references the internal `UserAccount.Id` ([user-claims.md](user-claims.md#users-in-your-database)); the
  query reaches `sub` through the navigation, so the foreign key never holds an Auth0 identifier.
- Another user's resource answers 404, not 403, so its existence is not revealed (`dotnet-owasp-security`,
  `dotnet-problem-details`). The resource-based `ResourceOwnerHandler` of `dotnet-owasp-security` compares GUIDs: with
  Auth0, compare the owner's internal id with the caller's `UserAccount.Id`, never a parsed `sub`.
- Tenant and organization filters come from claims (`CurrentUser.OrganizationId`, `Metadata("tenant_id")`), never from
  request parameters. The `ITenantContext` of `dotnet-owasp-security` (a `Guid`) is implemented from `CurrentUser`: map
  the Auth0 organization id (`org_…`) or the `tenant_id` value to your tenant's `Guid` (a lookup table, cached), and
  fail closed when the claim is missing.

## Errors

| Situation | Status | Body |
|---|---|---|
| No token, invalid or expired token | 401, `WWW-Authenticate: Bearer` (with `error="invalid_token"` for bad tokens) | Problem Details when the client accepts JSON |
| Valid token, not allowed | 403 | Problem Details |
| Resource of another user | 404 | Problem Details |

Clients refresh the token and retry once on 401; they never retry 403.
