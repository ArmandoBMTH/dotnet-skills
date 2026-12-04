# Security and privacy

Telemetry leaves the process and is kept for weeks in systems with broad access. Treat every log field, span attribute,
metric tag and baggage entry as data that many people will read. This page applies the logging and monitoring controls of
the `dotnet-owasp-security` skill (OWASP A09) to OpenTelemetry.

## Contents
- [What never goes into telemetry](#what-never-goes-into-telemetry)
- [Untrusted incoming context](#untrusted-incoming-context)
- [Exporter and collector security](#exporter-and-collector-security)
- [Security events](#security-events)

## What never goes into telemetry

| Data | Where it leaks | Control |
|---|---|---|
| Passwords, tokens, API keys, cookies, `Authorization` headers | Logged requests, exception messages, span attributes | Never log headers or bodies wholesale; HTTP logging middleware only with an allow-list of headers |
| Connection strings | Startup logs, exceptions | Log the server name only |
| Personal data (names, email, phone, addresses, document numbers) | Templates, scopes, span tags, Redis key names, SQL parameter values | Identifiers instead of personal data; redaction for what must stay; SQL parameter capture off |
| Payment card data | Anywhere | Never; not even masked beyond the last four digits |
| Data of other tenants | Shared dashboards | Tenant id as a field, access control in the backend |

The audit script flags templates with placeholders such as `{Password}`, `{Token}` or `{Email}` (rule OBS006).

## Untrusted incoming context

- `traceparent` from the internet is client input. ASP.NET Core validates its format; `TrustRemoteSampling = false`
  samples remote parents at random, so neither the sampled flag nor a chosen trace id forces recording
  ([trace-context.md](trace-context.md#sampling)).
- `baggage` and `tracestate` from the internet must not drive decisions or be copied into logs. They are forwarded by
  default; `TrustRemoteBaggage = false` drops them at the edge ([trace-context.md](trace-context.md#baggage)).
- Trace ids shown to users reveal nothing (random), and grant nothing: support must still authenticate the requester.

## Exporter and collector security

- OTLP to a remote collector over TLS (`https://` endpoint), with credentials in `OTEL_EXPORTER_OTLP_HEADERS` from the
  secret store.
- The collector's OTLP receivers listen on the private network only; a collector exposed for browser telemetry is a
  separate, rate-limited endpoint with CORS limited to the site's origins.
- Restrict who can read logs and traces; set retention by data class.

## Security events

Log authentication failures, authorization denials, rate limit rejections and input validation failures at
`Information` or `Warning` with the trace id, the user identifier (not the name) and the source address as the
`dotnet-owasp-security` skill describes, so an investigation can follow one attacker's requests by trace and by user.
