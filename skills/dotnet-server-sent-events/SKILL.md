---
name: dotnet-server-sent-events
description: Designs, implements and reviews server-sent events (SSE) in ASP.NET Core 10 / C# 14 - when SSE is the right transport, the text/event-stream protocol (event, data, id, retry, Last-Event-ID, 204), .NET 10 TypedResults.ServerSentEvents and System.Net.ServerSentEvents (SseItem, SseFormatter, SseParser), connection handling (immediate first event, heartbeats through proxies, lifetime caps, graceful shutdown, per-user limits, HTTP/2), memory (serialize once, bounded per-subscriber buffers, slow-consumer disconnect, bounded replay window), streaming without gaps (resume from Last-Event-ID or a snapshot position, reset when too old), scale-out across instances with a Valkey stream backplane, browser EventSource and resilient .NET clients, security and tests. Ships reusable code with tests, a sample with a browser client and an audit script. Use whenever an application pushes live updates from server to clients over HTTP.
when_to_use: Trigger on "server-sent events", "SSE", "text/event-stream", "EventSource", "TypedResults.ServerSentEvents", "SseItem", "SseParser", "SseFormatter", "Last-Event-ID", "event stream", "push updates to the browser", "live updates", "real-time updates", "streaming updates", "progress updates", "notification feed", "dashboard updates", "long polling", "WebSockets vs SSE", "SignalR alternative", "stream LLM tokens", "SSE heartbeat", "SSE keep-alive", "proxy buffering", "X-Accel-Buffering", "SSE reconnect", "SSE backplane".
argument-hint: "[endpoint, Program.cs, client, design question or file to review]"
metadata:
  version: 1.0.0
  language: en
  target-framework: net10.0
  standards: WHATWG HTML Living Standard (server-sent events), RFC 9110, RFC 9113
---

# Server-sent events in ASP.NET Core 10

Goal: live updates pushed from the server over plain HTTP that **never silently lose an event**, keep **bounded
memory** whatever the number or speed of clients, survive proxies, deployments and restarts, and stay secure, using
the built-in .NET 10 APIs.

Arguments received: $ARGUMENTS

## Principles

1. **SSE is for server-to-client streams.** One direction, text, over HTTP, with automatic reconnection in browsers.
   Two-way, binary or very high-frequency traffic needs another transport ([references/choosing-a-transport.md](references/choosing-a-transport.md)).
2. **Use the built-in APIs.** `TypedResults.ServerSentEvents` writes the stream; `System.Net.ServerSentEvents` (in the
   .NET 10 runtime) formats and parses it. No third-party SSE library ([references/server-endpoints.md](references/server-endpoints.md)).
3. **Decide before the first byte.** Validate input, authenticate and authorize **before** streaming: once the first
   event is written the status is 200 and cannot become a Problem Details error.
4. **Send the first event at once.** Response headers leave with the first event; an immediate heartbeat with `retry`
   opens the connection for clients, proxies and resilience timeouts.
5. **Every connection ends cleanly.** Heartbeats below every idle timeout, a maximum lifetime, a clean end on
   `ApplicationStopping`, and a cap on open streams per user ([references/connections-and-lifetime.md](references/connections-and-lifetime.md)).
6. **One producer, many readers, bounded memory.** Serialize each event once; give each subscriber a bounded buffer and
   **disconnect** a subscriber that falls behind instead of buffering for it ([references/fan-out-and-memory.md](references/fan-out-and-memory.md)).
7. **No gaps.** Every event has an `id`; a reconnection replays from `Last-Event-ID`; a first connection starts from the
   position returned with the snapshot; a position too old produces a `reset` that makes the client reload.
8. **Several instances share one ordered log.** A Valkey stream assigns the identifiers and feeds every instance; Pub/Sub
   only wakes the readers ([references/scaling-out.md](references/scaling-out.md)).
9. **Clients are part of the design.** Handle the browser giving up on non-200 responses; bound event size and idle time
   in .NET clients ([references/clients.md](references/clients.md)).
10. **Streams are an attack surface.** Authorize every event by audience, never put tokens in URLs, validate
    `Last-Event-ID`, limit connections ([references/security.md](references/security.md)).

## Is SSE the right tool?

| Need | Choose |
|---|---|
| Server pushes updates, notifications, progress, dashboards, generated text to browsers or services | **SSE** |
| Client also sends frequent messages on the same connection (chat typing, games, collaborative editing) | WebSockets or SignalR |
| Binary payloads, or thousands of messages per second per client | WebSockets, or gRPC streaming between services |
| Updates every few minutes, or clients that cannot keep a connection | Polling with `ETag` / `Cache-Control` |
| Server-to-server notifications to a URL owned by another system | Webhooks |
| Notify users whose page is closed | Browser Push API (service worker) |

## Workflow

- [ ] 1. **Transport**: confirm SSE fits; name the streams (one hub per stream, for example `orders`).
- [ ] 2. **Events**: define event types (`order-status-changed`), small payloads with identifiers instead of whole
      documents, a JSON source-generation context, and who may receive each one (audience).
- [ ] 3. **Install the kit**: `bash ${CLAUDE_SKILL_DIR}/scripts/install-sse-kit.sh <project> <namespace>`
      (add `--valkey` for several instances).
- [ ] 4. **Register**: `AddServerSentEvents()`, `AddSseEventHub("orders")`, a concurrency rate limiter per user,
      `AddRequestTimeouts()` if used.
- [ ] 5. **Endpoint**: validate `Last-Event-ID` with `LastEventId.TryRead`, authorize, then
      `TypedResults.ServerSentEvents(policy.Apply(hub.StreamAsync(lastEventId, filter)))` with
      `.WithServerSentEvents()` and `.RequireRateLimiting(...)`.
- [ ] 6. **Publish** after the database commit, from one place (`hub.Publish` or `backplane.PublishAsync`), and return the
      stream position with every snapshot the client loads. If losing a notification after a crash or a Valkey error is
      not acceptable, publish from an Outbox (`csharp-design-patterns`); otherwise log the failure and accept that
      clients see the change on their next reload.
- [ ] 7. **Client**: the browser sample in `assets/sample/wwwroot`, or `SseClient` in .NET.
- [ ] 8. **Infrastructure**: HTTP/2 or HTTP/3 to browsers, proxy buffering off, idle timeouts above the heartbeat.
- [ ] 9. **Tests**: hub and policy unit tests, endpoint tests that read the stream, backplane tests with Valkey
      ([references/testing.md](references/testing.md)).
- [ ] 10. **Audit**: `bash ${CLAUDE_SKILL_DIR}/scripts/audit-sse.sh <path>`.

## Example

```csharp
builder.Services.AddServerSentEvents();
builder.Services.AddSseEventHub("orders", options => options.ReplayCapacity = 2048);
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = RateLimiterProblemDetails.OnRejectedAsync;   // 429 as Problem Details (dotnet-problem-details kit)
    options.AddPolicy("order-stream-connections", context => RateLimitPartition.GetConcurrencyLimiter(
        context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
        _ => new ConcurrencyLimiterOptions { PermitLimit = 3, QueueLimit = 0 }));
});

app.MapGet("/api/orders/events", Results<ServerSentEventsResult<string>, ValidationProblem> (
        HttpRequest request, ClaimsPrincipal user,
        [FromKeyedServices("orders")] SseEventHub hub, SseConnectionPolicy connectionPolicy) =>
    {
        if (!LastEventId.TryRead(request, out string? lastEventId))
        {
            return LastEventId.ToValidationProblem(request);   // 400 with errorCodes ["LastEventId.Invalid"]
        }

        string userId = (user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier))!;
        return TypedResults.ServerSentEvents(connectionPolicy.Apply(
            hub.StreamAsync(lastEventId, sseEvent => sseEvent.Audience is null || sseEvent.Audience == userId)));
    })
    .RequireAuthorization()
    .WithServerSentEvents()
    .RequireRateLimiting("order-stream-connections");

// After the change is committed: serialized once, delivered to the owner's open streams.
hub.Publish("order-status-changed", JsonSerializer.Serialize(change, OrderJsonContext.Default.OrderStatusChanged), audience: ownerId);
```

The stream then reads, on the wire (verified with .NET 10):

```text
event: heartbeat
data: 
retry: 5231

event: ready
data: 
id: 3f9a1c2e-41

event: order-status-changed
data: {"orderId":"6f1c…","status":"Shipped"}
id: 3f9a1c2e-42
```

## Defaults of the kit

| Setting | Default | Why |
|---|---|---|
| Heartbeat | 15 s of silence | Below common proxy idle timeouts (60 to 100 s); the spec suggests about 15 s |
| Maximum connection lifetime | 30 min | Re-authorizes and rebalances clients; reconnection replays, so nothing is lost |
| `retry` sent to clients | 3 s + random 0 to 5 s | Spreads reconnections after a deployment |
| Replay window | 1024 events per stream | Covers typical disconnections; older positions get `reset` |
| Buffer per subscriber | 256 events | A slower client is disconnected and replays on reconnection |
| Client: max event size, idle timeout | 64 KiB, 45 s | Bounded memory; detects dead connections that never closed |

## What not to do

- Writing `text/event-stream` by hand with `Response.WriteAsync("data: ...")` on .NET 10: use
  `TypedResults.ServerSentEvents`.
- Waiting for the first real event to send headers, so proxies and attempt timeouts close the request.
- `Channel.CreateUnbounded` per connection, or `BoundedChannelFullMode.DropOldest` that silently loses events.
- Querying the database per connection in a loop, or keeping a scoped `DbContext` open for the life of a stream.
- Serializing the same event once per subscriber.
- Infinite streams that ignore `ApplicationStopping`: every deployment waits for the shutdown timeout and then
  aborts them.
- `HttpClient.GetStringAsync` or `GetAsync` without `HttpCompletionOption.ResponseHeadersRead` on a stream.
- Access tokens in the `EventSource` URL; trusting `Last-Event-ID` without validation.
- Valkey Pub/Sub alone as a backplane with replay: it is at most once and carries no order guarantee for replay.
- HTTP/1.1 to browsers with several tabs: browsers allow about six connections per origin.

## Related skills

- `dotnet-opentelemetry`: exporting `SseMetrics`, tracing publications in the producer's trace, stream logs with
  trace ids.
- `dotnet-redis-patterns`: Valkey connection, key naming, ACLs and Testcontainers; the backplane uses its shared
  `IConnectionMultiplexer`.
- `dotnet-problem-details`: errors before the stream starts (400, 401, 404, 429; a concurrency limiter gives no
  `Retry-After`). Browsers accept only `text/event-stream`, so they see the status code, not the problem body.
- `dotnet-input-validation`: `Last-Event-ID` and query parameters as untrusted input.
- `csharp-result-pattern`: expected failures before streaming, translated once to HTTP.
- `dotnet-owasp-security`: authentication, CORS, rate limiting and logging of the stream endpoints.
- `dotnet-auth0`: stream endpoints protected by Auth0 tokens and permissions; through a Next.js backend for frontend
  the browser reaches the stream with its session cookie and the server adds the token.
- `csharp-design-patterns`: Observer and Outbox (publish after commit); license policy.
- `entity-framework-core`: `IDbContextFactory<T>` for reads during a stream; with `EnableRetryOnFailure`, publish after
  the execution strategy completes, never inside the retried delegate.
- `dotnet-resilience`: timeouts, retries and circuit breakers of the calls a stream makes; the HTTP resilience timeouts
  do not cover a stream's body.
- `dotnet-testing`: which tests the stream deserves; `csharp-coding-standards`: conventions of the code;
  `csharp-algorithm-complexity`: cost of fan-out and filters.
- `dotnet-clean-architecture`: the `Realtime` folders of a modular monolith (building block and modules).

## References

- [references/choosing-a-transport.md](references/choosing-a-transport.md) — SSE vs WebSockets, SignalR, polling, gRPC, webhooks.
- [references/protocol.md](references/protocol.md) — wire format, fields, reconnection rules of browsers, what .NET writes.
- [references/server-endpoints.md](references/server-endpoints.md) — `TypedResults.ServerSentEvents`, sources, serialization, errors, MVC, OpenAPI.
- [references/connections-and-lifetime.md](references/connections-and-lifetime.md) — first event, heartbeats, lifetime, shutdown, limits, proxies, HTTP/2.
- [references/fan-out-and-memory.md](references/fan-out-and-memory.md) — hub design, backpressure, replay window, memory budget.
- [references/scaling-out.md](references/scaling-out.md) — several instances, Valkey stream backplane, deployments.
- [references/clients.md](references/clients.md) — browser `EventSource`, fetch streaming, .NET `SseClient`, Blazor.
- [references/security.md](references/security.md) — authentication, authorization per event, CORS, limits, data exposure.
- [references/testing.md](references/testing.md) — what to test and how, with timeouts that never hang.
- [references/libraries.md](references/libraries.md) — built-in APIs, packages, versions and licenses.
- [references/sources.md](references/sources.md) — sources and the behavior verified by running code.

## Scripts and assets

| Path | Purpose |
|---|---|
| `scripts/install-sse-kit.sh <dest> <ns> [--valkey] [--tests] [--force]` | Copies the kit with your namespace; with `--tests`, only its tests |
| `scripts/audit-sse.sh <path> [--strict]` | Finds hand-written streams, unbounded buffers, buffered clients, unvalidated `Last-Event-ID`, tokens in URLs and other risks (rules SSE001–SSE010) |
| `assets/code` | `SseEventHub`, `SseSubscription`, `SseConnectionPolicy`, `LastEventId`, `WithServerSentEvents()`, `SseMetrics`, registration; `Client/` (`SseClient`, `EventSizeGuardStream`); `Valkey/` (`ValkeySseBackplane`) |
| `assets/sample` | An order status stream per user with snapshot position, rate limit and a browser client (`wwwroot`) |
| `assets/tests` | xUnit v3 tests of the kit and the sample endpoint (in memory, run), and of the Valkey backplane (they need Docker) |
