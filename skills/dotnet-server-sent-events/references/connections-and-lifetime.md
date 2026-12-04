# Connections and their lifetime

An SSE connection is a request that lasts minutes or hours. Each one holds a socket, a Kestrel connection or HTTP/2
stream, an iterator and a subscriber buffer. These rules keep their number, duration and cost under control.

## Contents
- [The connection policy of the kit](#the-connection-policy-of-the-kit)
- [First event and headers](#first-event-and-headers)
- [Heartbeats](#heartbeats)
- [Maximum lifetime](#maximum-lifetime)
- [Graceful shutdown](#graceful-shutdown)
- [Request timeouts middleware](#request-timeouts-middleware)
- [Limiting open streams](#limiting-open-streams)
- [Kestrel limits](#kestrel-limits)
- [HTTP versions](#http-versions)
- [Proxies, load balancers and CDNs](#proxies-load-balancers-and-cdns)
- [Detecting disconnected clients](#detecting-disconnected-clients)

## The connection policy of the kit

`SseConnectionPolicy.Apply(source)` wraps any `IAsyncEnumerable<SseItem<T>>`:

1. Yields a heartbeat immediately, with `retry` = `ReconnectionDelay` + random `ReconnectionJitter`.
2. Reads the source; when it is silent for `HeartbeatInterval`, yields a heartbeat and keeps the pending read.
3. Ends the stream normally when the client disconnects, the maximum lifetime passes, or the application stops.
4. On the way out, cancels the source and waits for its pending read, so no iterator outlives the request.

Register with `AddServerSentEvents(options => ...)`; the options are validated at startup.

## First event and headers

`TypedResults.ServerSentEvents` sends the response headers together with the first event (verified: with a source that
waits 3 seconds, the headers arrive after 3 seconds). Until then the client, the proxies and any resilience handler on a
.NET client see a request without a response, and attempt timeouts may cancel it. The immediate heartbeat sends the
headers at once.

## Heartbeats

- Idle timeouts close silent connections at every hop. Common defaults: nginx `proxy_read_timeout` 60 s, YARP
  `ActivityTimeout` 100 s, AWS Application Load Balancer idle timeout 60 s, Cloudflare 100 s, Azure Load Balancer 4 min.
  The specification suggests a keep-alive about every 15 seconds; the kit's default is 15 s of silence.
- A heartbeat is an event of type `heartbeat` with empty data and no `id`: it does not move the client's position and
  does not reach `onmessage` handlers.
- Heartbeats are sent only after a silent interval, not on a fixed schedule, so a busy stream sends none.
- Clients use the heartbeat to detect dead connections: a .NET client reconnects when nothing arrives for two or three
  intervals (`SseClientOptions.IdleTimeout`, 45 s).

## Maximum lifetime

`MaxConnectionLifetime` (default 30 minutes) ends a stream normally and the client reconnects with its last identifier,
losing nothing. It:

- re-runs authentication and authorization, so revoked access and expired sessions take effect;
- rebalances clients after instances are added (otherwise early instances keep every long-lived client);
- bounds the effect of leaks in a single connection.

The reconnection delay (`retry` with jitter) spreads the reconnections.

## Graceful shutdown

On stop, the host waits for running requests up to `HostOptions.ShutdownTimeout` (30 seconds by default) and then
aborts them. An open stream is a running request: verified on .NET 10, an app with one open stream took **30.1 s** to
stop, and **0.1 s** when the stream observed `IHostApplicationLifetime.ApplicationStopping`. `SseConnectionPolicy` links
`ApplicationStopping`, so every stream ends at once and clients reconnect to another instance after their `retry` delay.
In orchestrators, keep the readiness probe failing during shutdown so new connections go elsewhere.

## Request timeouts middleware

`AddRequestTimeouts()` with a default policy would cancel every stream at that timeout. `.WithServerSentEvents()` adds
`DisableRequestTimeout()` to the endpoint; with controllers use `[DisableRequestTimeout]`.

## Limiting open streams

Each stream holds resources until it ends, so limit **concurrency**, not request rate:

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = RateLimiterProblemDetails.OnRejectedAsync;   // 429 as Problem Details (dotnet-problem-details kit)
    options.AddPolicy("order-stream-connections", context => RateLimitPartition.GetConcurrencyLimiter(
        context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
        _ => new ConcurrencyLimiterOptions { PermitLimit = 3, QueueLimit = 0 }));
});
```

- The permit is held for the whole request, so it counts open streams per user (verified: the fourth stream of a user
  with a limit of three receives 429).
- `QueueLimit = 0`: a queued stream request would wait for another stream to end, which may take hours.
- Add a global limit per instance (a concurrency limiter partitioned by a constant) sized from the memory budget
  ([fan-out-and-memory.md](fan-out-and-memory.md#memory-budget)).
- Write the 429 with `RateLimiterProblemDetails.OnRejectedAsync` of the `dotnet-problem-details` skill, as for every
  other endpoint (a concurrency limiter provides no `Retry-After`). Only clients that accept `application/problem+json`
  receive the body (`SseClient` does); a browser `EventSource` accepts only `text/event-stream` and sees the status code
  (verified). Browsers do not retry a 429 by themselves; the sample client does, with backoff.
- Anonymous streams are partitioned by IP address at most; prefer requiring authentication.

## Kestrel limits

| Setting | Default | For SSE |
|---|---|---|
| `Limits.MaxConcurrentConnections` | Unlimited | Set it per instance as a hard ceiling (each HTTP/1.1 stream is one connection) |
| `Limits.Http2.MaxStreamsPerConnection` | 100 | Concurrent streams per HTTP/2 connection; beyond it, further requests wait for a free slot |
| `Limits.MinResponseDataRate` | 240 bytes/s after a 5 s grace | Applies only while the server is writing; it disconnects clients that read too slowly. Keep it |
| `Limits.KeepAliveTimeout` | 130 s | Applies between requests, not to an active stream |

## HTTP versions

- Serve browsers over **HTTP/2 or HTTP/3** (TLS): HTTP/1.1 allows about six connections per origin shared by every tab,
  and each open stream holds one, so the seventh tab hangs.
- Under HTTP/1.1, keep one stream per page and multiplex event types over it; for several tabs, share one stream
  through a `SharedWorker` or a `BroadcastChannel` leader tab.

## Proxies, load balancers and CDNs

| Component | What to configure |
|---|---|
| nginx | `proxy_buffering off;` (or rely on the `X-Accel-Buffering: no` header the kit sends), `proxy_read_timeout` above the heartbeat, `proxy_http_version 1.1;` and an empty `Connection` header for upstream keep-alive |
| YARP | Streams without buffering by default; keep `ActivityTimeout` (100 s) above the heartbeat |
| Cloud load balancers | Idle timeout above the heartbeat; HTTP/2 to clients |
| CDNs | Bypass caching for the stream path; make sure the CDN supports streaming responses and does not buffer them |
| IIS (in-process) | Disable dynamic compression for the stream path; `Content-Encoding: identity` already prevents ASP.NET Core compression |

Test through the real chain: `curl -N -H "Accept: text/event-stream" https://host/api/orders/events` must print the
first heartbeat at once and each event as it is published.

## Detecting disconnected clients

The server learns that a client left when the connection closes (`RequestAborted` fires) or when a write fails. A
client whose network vanished without closing is detected by the next heartbeat write failing or by
`MinResponseDataRate`, which is another reason to keep heartbeats. Every stream also ends at the maximum lifetime.
