# Security

Map to the OWASP controls of the `dotnet-owasp-security` skill; this page covers what is specific to streams.

## Contents
- [Authentication](#authentication)
- [Authorization per event](#authorization-per-event)
- [Input: Last-Event-ID and query parameters](#input-last-event-id-and-query-parameters)
- [Resource exhaustion](#resource-exhaustion)
- [CORS and CSRF](#cors-and-csrf)
- [Data exposure and logging](#data-exposure-and-logging)
- [Clients](#clients)

## Authentication

- Browsers: a hardened session cookie (`HttpOnly`, `Secure`, `SameSite`, `__Host-` prefix). On .NET 10,
  `ServerSentEventsResult` marks the endpoint so cookie authentication answers 401 instead of redirecting.
- Services: bearer tokens in the `Authorization` header, refreshed by a handler on each reconnection.
- Never accept access tokens in the query string (logs, history, `Referer`); use a short-lived single-use ticket if a
  URL credential is unavoidable ([clients.md](clients.md#when-the-browser-needs-headers)).
- A stream outlives the token or session that opened it: the maximum lifetime (30 minutes by default) re-authenticates
  every client. With access tokens of a few minutes (Auth0 through a backend for frontend, `dotnet-auth0`), set it
  close to the token lifetime so a removed permission ends at the next reconnection. Shorten it for sensitive data, or end the streams of a user when their access is revoked (publish an
  `access-revoked` event for that audience, which the client handles by closing its stream; its next connection is
  refused).

## Authorization per event

- Authorize the **subscription** before the stream starts (the user may see this stream at all).
- Authorize **every event** with the audience: each event carries the key of who may receive it, and the subscriber
  filter is built from the authenticated user, never from a client parameter such as `?userId=`.
- Replay applies the same filter, so reconnecting never reveals events of other audiences.
- Broadcast events (`Audience = null`) must contain nothing user-specific.
- Tenant isolation: include the tenant in the audience key (`tenant:42:user:7`), or use one hub per tenant group.

## Input: Last-Event-ID and query parameters

`Last-Event-ID` and `?lastEventId=` are untrusted. `LastEventId.TryRead` accepts only the identifier format the
server issues (up to 128 characters among letters, digits and `. _ : -`), rejects repeated headers and answers 400
otherwise. Identifiers are positions, not permissions: a guessed identifier only selects where replay starts, and the
filter still decides what is sent. Validate any other parameter (`jobId`) as in the `dotnet-input-validation` skill.

## Resource exhaustion

| Attack or failure | Control |
|---|---|
| Opening many streams | Concurrency limiter per user and globally; `MaxConcurrentConnections`; require authentication |
| Slow reading to make the server buffer | Bounded buffer per subscriber with disconnect; Kestrel `MinResponseDataRate` |
| Never-ending connections | Maximum lifetime; end on shutdown |
| Reconnection loops | `retry` with jitter; 429 from the concurrency limiter; rate limit on the snapshot endpoint |
| Huge replay requests | Replay limited to the in-memory window; older positions get `reset` |

## CORS and CSRF

- Streams are `GET` requests that change nothing, so CSRF does not apply to them; never change state through a stream
  request. State changes stay in `POST`/`PUT`/`DELETE` endpoints protected as the `dotnet-owasp-security` skill
  describes.
- Cross-origin `EventSource` with cookies needs a CORS policy with the exact origin and `AllowCredentials()`; never
  combine credentials with a wildcard origin. A `SameSite=Lax` cookie travels only between origins of the same site
  (subdomains); a cross-site stream needs `SameSite=None; Secure`, so prefer serving the stream from the same site.
  Allow the `Last-Event-ID` request header in the policy (`WithHeaders`), since reconnections send it.

## Data exposure and logging

- Events are data sent to clients: apply the same field-level rules as API responses (no internal identifiers, no
  secrets, no personal data that the receiver may not see).
- Do not log event payloads; log stream names, counts, audiences as opaque identifiers and disconnect reasons.
- The Valkey backplane stores payloads in memory for the life of the stream entries; protect it with TLS and an ACL
  user ([scaling-out.md](scaling-out.md#keys-eviction-and-permissions)).

## Clients

- Browser code renders event data with `textContent` or a framework's escaping, never `innerHTML`.
- .NET clients bound event size and idle time (`SseClient`), validate the content type and deserialize with
  source-generated, strict JSON settings.
