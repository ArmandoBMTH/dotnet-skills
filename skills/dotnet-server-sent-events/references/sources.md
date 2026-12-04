# Sources

Documentation and source code consulted (December 2026), plus the behavior verified by running the kit, the sample and
small experiments with the .NET 10 SDK (10.0.404, runtime 10.0.15).

## Specifications

- [WHATWG HTML Living Standard: Server-sent events](https://html.spec.whatwg.org/multipage/server-sent-events.html) —
  event stream format, `Last-Event-ID`, reconnection, failing the connection on non-200 responses, 204 to stop,
  authoring note about keep-alive comments every 15 seconds.
- [RFC 9110 HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110) (`Retry-After`, status codes) and
  [RFC 9113 HTTP/2](https://www.rfc-editor.org/rfc/rfc9113) (stream multiplexing).
- [MDN: Using server-sent events](https://developer.mozilla.org/en-US/docs/Web/API/Server-sent_events/Using_server-sent_events)
  and [EventSource](https://developer.mozilla.org/en-US/docs/Web/API/EventSource) — connection limit over HTTP/1.1,
  `withCredentials`.

## .NET APIs and source

- [TypedResults.ServerSentEvents](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.http.typedresults.serversentevents?view=aspnetcore-10.0).
- [ServerSentEventsResult source (release/10.0)](https://github.com/dotnet/aspnetcore/blob/release/10.0/src/Http/Http.Results/src/ServerSentEventsResult.cs).
- [System.Net.ServerSentEvents namespace](https://learn.microsoft.com/en-us/dotnet/api/system.net.serversentevents?view=net-10.0),
  [SseFormatter](https://learn.microsoft.com/en-us/dotnet/api/system.net.serversentevents.sseformatter?view=net-10.0),
  [SseParser&lt;T&gt;](https://learn.microsoft.com/en-us/dotnet/api/system.net.serversentevents.sseparser-1?view=net-10.0)
  and [their source (release/10.0)](https://github.com/dotnet/runtime/tree/release/10.0/src/libraries/System.Net.ServerSentEvents/src/System/Net/ServerSentEvents).
- [SignalR stateful reconnect](https://learn.microsoft.com/en-us/aspnet/core/signalr/configuration?view=aspnetcore-10.0#configure-stateful-reconnect).
- [Blazor WebAssembly streams HttpClient responses by default (.NET 10 breaking change)](https://learn.microsoft.com/en-us/dotnet/core/compatibility/networking/10.0/default-http-streaming).
- [Rate limiting middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0),
  [request timeouts middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/timeouts?view=aspnetcore-10.0),
  [Kestrel limits](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/options?view=aspnetcore-10.0).
- [Valkey streams (XADD, XRANGE)](https://valkey.io/topics/streams-intro/), [XINFO STREAM (max-deleted-entry-id)](https://valkey.io/commands/xinfo-stream/) and
  [Pub/Sub delivery semantics](https://valkey.io/topics/pubsub/).
- [nginx proxy module (proxy_buffering, X-Accel-Buffering, proxy_read_timeout)](https://nginx.org/en/docs/http/ngx_http_proxy_module.html).

## Verified by running code

| Fact | Where it is used |
|---|---|
| `System.Net.ServerSentEvents.dll` ships in `Microsoft.NETCore.App` 10.0.15; no package is needed on `net10.0` | [libraries.md](libraries.md) |
| `TypedResults.ServerSentEvents` sends the headers only with the first event (a source that waits 3 s delays the headers 3 s) | [connections-and-lifetime.md](connections-and-lifetime.md#first-event-and-headers) |
| Each event reaches the client as soon as it is produced; headers are `text/event-stream`, `Cache-Control: no-cache,no-store`, `Pragma: no-cache`, `Content-Encoding: identity`; the response compression middleware leaves the stream uncompressed even when `text/event-stream` is in its MIME types | [protocol.md](protocol.md#what-net-10-writes) |
| Empty data is written as `data: `; multi-line data as one `data:` line per line | [protocol.md](protocol.md#what-net-10-writes) |
| An open stream delays host shutdown by 30.1 s; observing `ApplicationStopping` brings it to 0.1 s | [connections-and-lifetime.md](connections-and-lifetime.md#graceful-shutdown) |
| `HttpClient.Timeout` (2 s) and `AddStandardResilienceHandler` timeouts (2 s total, 1.5 s attempt) did not interrupt a 4-second stream read with `ResponseHeadersRead` | [clients.md](clients.md#httpclient-facts-verified-on-net-10) |
| `TestServer` delivers events progressively, so endpoint tests read live streams | [testing.md](testing.md#endpoint-tests-reading-the-stream-in-memory) |
| With `Accept: text/event-stream` (what `EventSource` sends), a 401 is `text/plain` and a `ValidationProblem` has no `traceId`; adding `application/problem+json;q=0.9` (what `SseClient` sends) returns full Problem Details | [server-endpoints.md](server-endpoints.md#before-the-first-byte-validation-authorization-errors) |
| A concurrency limiter of 3 per user answers 429 to the fourth open stream | [connections-and-lifetime.md](connections-and-lifetime.md#limiting-open-streams) |
| The 60 tests of `assets/tests` that need no Docker pass (three consecutive runs; the hub tests also 30 times under CPU load). The Valkey backplane tests compile but have **not been run** here: they need Docker | [testing.md](testing.md) |
| Breaking the code on purpose fails the matching tests in each of ten cases: not linking `ApplicationStopping`, removing `X-Accel-Buffering`, no immediate first event, ignoring the filter on replay, no `reset` for an unknown position, a heartbeat that drops the pending item, accepting any `Last-Event-ID`, ignoring 204 in the client, disabling the size guard, dropping instead of disconnecting slow subscribers; and after the review: delivering preloaded events, losing the window start, not skipping for a position ahead, not pausing the client idle timer while the caller works | [testing.md](testing.md#tests-that-never-hang) |
| Every class in `assets/code`, `assets/sample` and `assets/tests` builds with the analyzers of `csharp-coding-standards` and warnings as errors | [SKILL.md](../SKILL.md) |
