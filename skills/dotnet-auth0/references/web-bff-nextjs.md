# Web: the Next.js backend for frontend

## Contents
- [The shape](#the-shape)
- [Auth0 client in Next.js](#auth0-client-in-nextjs)
- [Calling the .NET API from the server](#calling-the-net-api-from-the-server)
- [Refresh tokens and permission changes](#refresh-tokens-and-permission-changes)
- [What the .NET API sees and does](#what-the-net-api-sees-and-does)
- [Checklist](#checklist)

## The shape

```text
Browser ──(session cookie, same origin)──▶ Next.js server ──(Authorization: Bearer <access token>)──▶ .NET API
                                            │  @auth0/nextjs-auth0 v4
                                            └─ login/callback/logout with Auth0 (Regular Web Application)
```

- The browser holds only an encrypted, `HttpOnly` session cookie; it never sees the access or refresh token.
- The Next.js server is a confidential client (it has the client secret), obtains tokens for the API's audience and
  calls the API from route handlers, server actions and server components.
- The .NET API sees calls from a server, with `azp` = the Next.js application's client identifier, mapped to
  `WebBackendForFrontend`.

## Auth0 client in Next.js

`@auth0/nextjs-auth0` v4 (MIT); environment variables `AUTH0_DOMAIN`, `AUTH0_CLIENT_ID`, `AUTH0_CLIENT_SECRET`,
`AUTH0_SECRET` (session encryption, 32+ random bytes) and `APP_BASE_URL`:

```ts
// lib/auth0.ts
import { Auth0Client } from "@auth0/nextjs-auth0/server";

export const auth0 = new Auth0Client({
  authorizationParameters: {
    audience: process.env.API_AUDIENCE,                         // https://api.example.com
    scope: "openid profile email offline_access read:orders create:orders",
  },
  // The SDK defaults this to true, which exposes /auth/access-token to the browser.
  // A backend for frontend keeps tokens on the server.
  enableAccessTokenEndpoint: false,
});
```

```ts
// proxy.ts (Next.js 16; middleware.ts with an exported `middleware` function on Next.js 15)
import type { NextRequest } from "next/server";
import { auth0 } from "./lib/auth0";

export async function proxy(request: NextRequest) {
  return await auth0.middleware(request);   // mounts /auth/login, /auth/callback, /auth/logout, rolling sessions
}

export const config = {
  matcher: ["/((?!_next/static|_next/image|favicon.ico|sitemap.xml|robots.txt).*)"],
};
```

- `audience` is required: without it Auth0 issues an opaque token for `/userinfo` that the API rejects.
- `offline_access` gives a refresh token (the API must allow offline access).
- Under RBAC the `scope` requested is an upper bound; the `permissions` claim decides
  ([authorization-rbac.md](authorization-rbac.md)).

## Calling the .NET API from the server

```ts
// lib/api.ts (server only)
import "server-only";
import { auth0 } from "./auth0";

const apiBase = new URL(process.env.API_BASE_URL!);

// `path` is a path of the .NET API chosen by server code, never a URL taken from the request.
export async function callApi(path: string, init: RequestInit = {}): Promise<Response> {
  const url = new URL(path, apiBase);
  if (url.origin !== apiBase.origin) {
    throw new Error("The access token is only sent to the API.");
  }

  const { token } = await auth0.getAccessToken();            // refreshes when expired
  const headers = new Headers(init.headers);
  headers.set("Authorization", `Bearer ${token}`);
  if (!headers.has("Accept")) {
    headers.set("Accept", "application/json");
  }
  return fetch(url, { ...init, headers, cache: "no-store" }); // per-user data is never cached by Next.js
}
```

```ts
// app/api/orders/route.ts — the browser calls this same-origin route; the token never leaves the server
import { NextResponse } from "next/server";
import { callApi } from "@/lib/api";

export async function GET() {
  const response = await callApi("/api/orders");
  return new NextResponse(response.body, {
    status: response.status,
    headers: { "Content-Type": response.headers.get("Content-Type") ?? "application/json" },
  });
}
```

- A catch-all proxy route (`app/api/[...path]`) must map the incoming path to allowed API paths; an absolute URL
  in `path` would otherwise send the token to another host, which the origin check above refuses.
- Use it in route handlers and server actions. In server components `getAccessToken()` can refresh but cannot persist
  the new token set (they cannot set cookies); refresh in the proxy (`getAccessToken(request, response)`) when server
  components need tokens.
- Forward the .NET API's status and Problem Details bodies; map 401 to a new login and 403 to "not allowed", never
  retry 403.
- Trace context: `callApi` sends no `traceparent` by itself. With OpenTelemetry registered in Next.js
  (`instrumentation.ts`), the instrumented `fetch` adds it for the hosts the instrumentation propagates to (include the
  API's); otherwise each API request starts a new trace (`dotnet-opentelemetry`).
- Server-sent events from the API reach the browser the same way; the browser's `EventSource` uses the session cookie
  (`dotnet-server-sent-events`):

```ts
// app/api/orders/stream/route.ts — the stream goes through the BFF; the token stays on the server
import { callApi } from "@/lib/api";

export async function GET(request: Request) {
  const headers = new Headers({ Accept: "text/event-stream" });
  const lastEventId = request.headers.get("Last-Event-ID");          // resume without gaps after a reconnection
  if (lastEventId) {
    headers.set("Last-Event-ID", lastEventId);
  }
  const upstream = await callApi("/api/orders/stream", { headers, signal: request.signal }); // closes with the browser
  return new Response(upstream.body, {
    status: upstream.status,
    headers: {
      "Content-Type": upstream.headers.get("Content-Type") ?? "text/event-stream",
      "Cache-Control": "no-cache",
      "X-Accel-Buffering": "no",
    },
  });
}
```

- The token is checked when the stream opens, not while it stays open: keep the API's stream lifetime close to the
  access token lifetime (minutes) so a removed permission ends with the next reconnection, which obtains a fresh token.
- Route handlers that change data are protected against cross-site requests (same-site cookies, server actions'
  origin check, or an anti-forgery token): the session cookie is sent automatically.

## Refresh tokens and permission changes

- Enable refresh token rotation for the Next.js application with an **overlap period** (Applications → the app →
  Refresh Token Rotation): parallel requests refreshing at the same time otherwise invalidate the token family.
- Access tokens carry the roles and permissions of the moment they were issued. After changing a user's roles, the
  change reaches the API at the next refresh; `getAccessToken({ refresh: true })` forces it.
- Short access token lifetimes (minutes) bound how long a removed permission keeps working.

## What the .NET API sees and does

| Aspect | Value |
|---|---|
| `azp` | The Next.js application's client identifier → `WebBackendForFrontend` |
| `sub` | The Auth0 user id |
| Origin of the call | Server to server: no CORS policy is needed for it |
| Client IP in logs | The Next.js server's; forward the browser's address in a header the API trusts only from the BFF if needed |
| Web-only endpoints | `RequireClient(ApiClientKind.WebBackendForFrontend)` |

The API never accepts the session cookie, never redirects to a login page, and answers 401/403 with Problem Details;
login, logout and the session are the BFF's job.

## Checklist

- [ ] Regular Web Application with secret only in the Next.js server's environment.
- [ ] `audience` and `offline_access` requested; `enableAccessTokenEndpoint: false`.
- [ ] No `NEXT_PUBLIC_` variable contains a secret or token; tokens never reach client components.
- [ ] Refresh token rotation with an overlap period.
- [ ] Calls with `cache: "no-store"`; OpenTelemetry in Next.js propagates the trace context to the API's host.
- [ ] The Next.js client identifier mapped to `WebBackendForFrontend` in the API's configuration.
