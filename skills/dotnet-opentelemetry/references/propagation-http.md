# Propagation over HTTP

## Contents
- [Browser to API](#browser-to-api)
- [Returning the trace to the client](#returning-the-trace-to-the-client)
- [API to API](#api-to-api)
- [Third-party services](#third-party-services)
- [Streams and long-lived requests](#streams-and-long-lived-requests)

## Browser to API

The page starts the trace, so the identifier exists before the request leaves the browser and can be shown to the user
even if the request never gets an answer:

- **With the OpenTelemetry JavaScript SDK** (Apache-2.0): its fetch and XMLHttpRequest instrumentations add `traceparent`
  to requests whose URLs match `propagateTraceHeaderCorsUrls`, and export browser spans to a collector endpoint exposed for
  browsers.
- **Without an SDK**: generate the header for each request (`assets/sample/wwwroot/ship.js`): 16 random bytes for the
  trace id, 8 for the span id, both non-zero, `00-<trace-id>-<span-id>-01`.
- Cross-origin APIs must allow the header: add `traceparent` and `tracestate` to `WithHeaders` of the CORS policy
  (`AddStrictCors` of the `dotnet-owasp-security` skill); `traceparent` is not a CORS-safelisted header, so it triggers a
  preflight.
- On error, show the trace id to the user ("Quote trace 0af7… to support"); the server logs carry the same id.
- Internet-facing services set `TrustRemoteSampling = false` ([trace-context.md](trace-context.md#sampling)): the
  browser chooses the trace id, the server decides at random whether to record it.

## Returning the trace to the client

| Mechanism | Status | Use |
|---|---|---|
| `traceId` in Problem Details | Built into ASP.NET Core and the `dotnet-problem-details` kit | Error responses to clients that accept JSON (a browser `EventSource` or `Accept: text/html` gets none) |
| Trace id in a success body | Application design | When the client stores a reference (a submitted request) |
| `Server-Timing: traceparent;desc="…"` | Convention used by the OpenTelemetry JavaScript document-load instrumentation | `UseServerTimingTraceparent()` adds it to every response |
| `traceresponse` header | Was in W3C Trace Context Level 2 drafts; not part of a published standard | Do not use |

`Server-Timing` is readable from browser code through `performance.getEntriesByType('resource')[i].serverTiming`;
cross-origin pages need `Timing-Allow-Origin`, and `fetch` code needs CORS `WithExposedHeaders("Server-Timing")` to read
the header itself.

## API to API

`HttpClient` adds `traceparent` (and `tracestate`) to every outgoing request: verified, the next service received the
same trace id, and its server span became a child of the client span. Nothing to code, as long as:

- clients come from `IHttpClientFactory` or `new HttpClient()` over the default `SocketsHttpHandler` (custom handlers that
  bypass it, or libraries with their own transport, need their own propagation);
- the receiving service is also instrumented, so its server span continues the trace;
- gateways and proxies forward `traceparent` and `tracestate` (most do; check custom ones).

The ASP.NET Core and `HttpClient` instrumentations follow the current HTTP semantic conventions (`http.request.method`,
`url.full`, `http.response.status_code`, `server.address`).

## Third-party services

Verified on .NET 10:

| Header | Sent to every host by default | How to stop it |
|---|---|---|
| `baggage` | Yes, from `Activity` baggage | `SocketsHttpHandler.ActivityHeadersPropagator = DistributedContextPropagator.CreateNoOutputPropagator()` on the third party's named client |
| `traceparent` | Yes, also with the no-output propagator, because the OpenTelemetry `HttpClient` instrumentation injects it itself; a `FilterHttpRequestMessage` that excludes the request does not stop it | Usually unnecessary: it carries only random identifiers |

```csharp
builder.Services.AddHttpClient("payments-provider")
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        ActivityHeadersPropagator = DistributedContextPropagator.CreateNoOutputPropagator(),
    });
```

The real risk is the content of baggage: keep it empty of personal data ([security.md](security.md)). Baggage and
`tracestate` sent **by clients** are forwarded too unless the service sets `TrustRemoteBaggage = false`
([trace-context.md](trace-context.md#baggage)).

## Streams and long-lived requests

A server-sent event stream or a long poll is one request, so one server span that lasts minutes; events published into
it come from other traces. Record the publication in the producer's trace, and do not try to give each event a span in
the stream's trace. The `dotnet-server-sent-events` skill's `SseMetrics` covers the stream side with metrics.
