# Auth0 tenant setup

## Contents
- [The API](#the-api)
- [Applications](#applications)
- [Roles and permissions](#roles-and-permissions)
- [The post-login Action](#the-post-login-action)
- [Token profiles](#token-profiles)
- [Environments, domains and Organizations](#environments-domains-and-organizations)

## The API

Dashboard → Applications → APIs → Create API:

| Setting | Value | Why |
|---|---|---|
| Identifier | `https://api.example.com` | The **audience**: clients request tokens for it, the API validates it. A URL by convention; it is never called |
| Signing algorithm | RS256 | The API validates with the tenant's public keys (JWKS); never HS256 for APIs |
| Enable RBAC | On | The `scope` becomes the intersection of what the app requested and what the user may do |
| Add Permissions in the Access Token | On when permissions are the source of truth | Adds the `permissions` claim (dialect `access_token_authz` or `rfc9068_profile_authz`) |
| Allow Offline Access | On | Lets the BFF and the mobile apps obtain refresh tokens |
| Token expiration | Minutes, not days: 5–15 min (`dotnet-owasp-security`) | Access tokens cannot be revoked; refresh tokens can |
| Permissions tab | `read:orders`, `create:orders`, … | The vocabulary of what can be done |

## Applications

One Auth0 application per client, each with its own client identifier, listed in `Auth0:Authorization:Clients`:

| Client | Application type | Grant types | Notes |
|---|---|---|---|
| Next.js web app | Regular Web Application | Authorization Code, Refresh Token | Confidential: has a client secret (server only). Callback `https://app.example.com/auth/callback`, logout URL, refresh token rotation with an overlap period |
| iOS app | Native | Authorization Code (PKCE), Refresh Token | Public: no secret. Callback through Universal Links (`https://…`); refresh token rotation |
| Android app | Native | Authorization Code (PKCE), Refresh Token | Public: no secret. Callback through Android App Links (`https://…`); refresh token rotation |
| Backend service | Machine to Machine | Client Credentials | Authorize it for the API with only the scopes it needs |

- Separate iOS and Android applications give separate client identifiers, statistics and settings; both map to
  `MobileApp`.
- Disable grant types each application does not use (Implicit, Password).
- Machine-to-machine applications get scopes on the API's "Machine to Machine Applications" tab.

## Roles and permissions

- User Management → Roles: create roles (`admin`, `sales`, `viewer`) and assign permissions of the API to each role.
- Assign roles to users (Dashboard, Management API, or automatically in an Action at sign-up).
- **Roles in the token**: Auth0 does not put roles in access tokens; the post-login Action adds them as a namespaced
  claim (a plain `roles` claim is reserved and would be dropped).
- **Permissions in the token**: "Add Permissions in the Access Token" puts the union of the user's permissions in
  `permissions`; nothing else is needed.

Two ways to run, both supported by the kit ([authorization-rbac.md](authorization-rbac.md)):

| Phase | Auth0 | API |
|---|---|---|
| Roles first | Roles assigned; Action adds the roles claim; permissions not in the token yet | `RolePermissions` maps each role to permissions |
| Permissions | RBAC + "Add Permissions in the Access Token" | `RolePermissions` emptied; the `permissions` claim decides |

## The post-login Action

`assets/auth0/post-login-action.js` (Actions → Library → Build Custom → Login / Post Login), then add it to the Login
flow:

- Runs only for the API's audience (`event.resource_server.identifier`).
- Adds `https://myapp.example.com/roles` from `event.authorization.roles`, plus `email` (when verified), `name` and an
  application-controlled `tenant_id` from `app_metadata`, all under the namespace configured in
  `Auth0:Authorization:ClaimsNamespace`.
- Never copies `user_metadata` into authorization decisions: users can change it.
- Keep it small: every claim makes every token larger, and tokens travel on every request.

## Token profiles

| Profile (dialect) | Client identifier claim | Header `typ` | `gty` | Notes |
|---|---|---|---|---|
| Auth0 (`access_token`, `access_token_authz`) | `azp` | `JWT` | Present for client credentials, password, refresh token | Default |
| RFC 9068 (`rfc9068_profile`, `rfc9068_profile_authz`) | `client_id` | `at+jwt` | Absent | Adds `jti`; standard format |

The kit reads `azp` or `client_id` and identifies machine tokens by `gty` or by the `@clients` suffix of `sub`, so both
profiles work (verified with tokens of each profile).

## Environments, domains and Organizations

- One tenant per environment (development, staging, production); never share production users with test tenants.
- With a custom domain, `Auth0:Domain` is the custom domain: the issuer of tokens requested through it is
  `https://login.example.com/`. The SDK can accept several custom domains (its Multiple Custom Domains option).
- B2B: Auth0 Organizations add `org_id` (and optionally `org_name`) to tokens; `CurrentUser.OrganizationId` exposes it,
  and data access must filter by it.
