# Clients

## Contents
- [Browser EventSource](#browser-eventsource)
- [When the browser needs headers](#when-the-browser-needs-headers)
- [.NET clients: SseClient](#net-clients-sseclient)
- [HttpClient facts verified on .NET 10](#httpclient-facts-verified-on-net-10)
- [Blazor](#blazor)

## Browser EventSource

`assets/sample/wwwroot/order-events.js` implements these rules:

- **Start from the snapshot position**: load the data and its stream position, then open
  `new EventSource('/api/orders/events?lastEventId=' + position)`. `EventSource` cannot set headers, so the first
  position goes in the query string; on automatic reconnections the browser sends `Last-Event-ID`, which the server
  prefers.
- **Listen by type** with `addEventListener('order-status-changed', ...)`; keep `event.lastEventId`.
- **Handle `reset`**: close, reload the snapshot, reconnect from the new position.
- **Handle `CLOSED`**: on `error`, if `readyState` is `EventSource.CONNECTING` the browser is already reconnecting; if it
  is `CLOSED`, the server answered with a status other than 200 (401, 429, 503) and the browser will not retry. Close
  it and reconnect with exponential backoff and jitter (or send the user to sign in after a 401, detected with a separate
  request).
- **One stream per page**, closed on `pagehide`; render data with `textContent`, never `innerHTML`.
- Cookies: same-origin `EventSource` sends them automatically. Cross-origin needs
  `new EventSource(url, { withCredentials: true })` and a CORS policy with that exact origin and `AllowCredentials()`;
  a `SameSite=Lax` cookie is sent only within the same site ([security.md](security.md#cors-and-csrf)).
- Errors before the stream: the browser sees only the status code (it does not accept `application/problem+json`).

## When the browser needs headers

`EventSource` cannot send `Authorization`. Options, in order of preference:

1. Same-site cookie authentication for the page (the sample).
2. A `fetch` request with `Authorization` and a reader over `response.body` that parses the stream; it must then
   implement reconnection, `Last-Event-ID`, `retry` and backoff itself. Use a maintained parser under a permissive
   license, or a few lines of code that split on blank lines.
3. A short-lived, single-use ticket obtained with the bearer token and passed in the URL, exchanged by the server on
   connection. Never put the access token itself in the URL: URLs end up in logs, browser history and monitoring tools.

## .NET clients: SseClient

`assets/code/Client/SseClient.cs` reads a stream from services, workers, desktop and mobile apps:

```csharp
builder.Services.AddHttpClient("order-events", client => client.BaseAddress = new Uri("https://orders.example.com/"));

SseClient client = new(httpClientFactory.CreateClient("order-events"), new SseClientOptions(), TimeProvider.System, logger);
await foreach (SseItem<string> item in client.ReadAsync(new Uri("api/orders/events", UriKind.Relative), lastEventId, stoppingToken))
{
    OrderStatusChanged change = JsonSerializer.Deserialize(item.Data, OrderJsonContext.Default.OrderStatusChanged)!;
    await HandleAsync(change, stoppingToken);   // keep the last processed item.EventId if processing must resume
}
```

| Behavior | Rule |
|---|---|
| 200 with `text/event-stream` | Reads; heartbeats are filtered out |
| Stream ends normally | Reconnects after the server's `retry` (or `ReconnectionDelay`) with `Last-Event-ID` |
| Network error, dropped connection, 408, 429, 5xx | Reconnects with exponential backoff up to `MaxReconnectionDelay`, honoring `Retry-After` |
| Nothing received for `IdleTimeout` | Treats the connection as dead and reconnects |
| 204 | Ends the enumeration |
| Other status, or 200 with another content type | Throws `HttpRequestException` with the status |
| Event larger than `MaxEventBytes` | Throws `InvalidDataException` (`EventSizeGuardStream`): `SseParser` itself has no size limit |

`SseClient` owns reconnection and backoff. If the standard resilience handler (`Microsoft.Extensions.Http.Resilience`)
is added to its `HttpClient`, disable its retry strategy and keep only its timeouts, or attempts multiply.

Authentication with bearer tokens goes in a `DelegatingHandler` that sets the header on every request, so each
reconnection uses a fresh token.

## HttpClient facts verified on .NET 10

| Fact | Consequence |
|---|---|
| `GetAsync` without `ResponseHeadersRead` (and `GetStringAsync`) buffer the whole body | On an endless stream they never return and memory grows; always use `ResponseHeadersRead` |
| `HttpClient.Timeout` applied only until the headers: a 4-second stream was read completely with a 2-second timeout | No need to set `Timeout.InfiniteTimeSpan` for streams; keep a finite timeout for connecting |
| `AddStandardResilienceHandler` with a 2-second total timeout and 1.5-second attempt timeout did not interrupt a 4-second stream | Its timeouts and retries cover connecting only; the stream needs its own idle timeout and reconnection (`SseClient`) |
| `System.Net.ServerSentEvents` is part of the .NET 10 runtime | No package reference for `net10.0` projects |

## Blazor

- **Blazor WebAssembly** on .NET 10 streams `HttpClient` responses by default (a breaking change from earlier versions,
  which buffered them), so `SseClient` works there; only asynchronous reads are supported. A browser `EventSource` through
  JavaScript interop is the alternative when cookies authenticate the user.
- **Blazor Server / interactive server rendering** already keeps a SignalR circuit per user: push updates into components
  from a server-side subscription to the hub (`hub.Subscribe`) instead of opening an SSE stream from the server to
  itself, and dispose the subscription with the component.
