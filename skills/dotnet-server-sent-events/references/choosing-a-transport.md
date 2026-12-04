# Choosing a transport

## Contents
- [Decision table](#decision-table)
- [Why SSE when it fits](#why-sse-when-it-fits)
- [When not to use SSE](#when-not-to-use-sse)
- [SSE compared with SignalR](#sse-compared-with-signalr)

## Decision table

| Transport | Direction | Payload | Reconnection and resume | Best for |
|---|---|---|---|---|
| **Server-sent events** | Server → client | UTF-8 text (usually JSON) | Built into browsers (`retry`, `Last-Event-ID`) | Notifications, status and progress updates, dashboards, feeds, generated text streamed token by token |
| WebSockets | Both ways | Text or binary frames | Application code | Chat, games, collaborative editing, frequent client messages |
| SignalR (MIT, part of ASP.NET Core) | Both ways, RPC style | JSON or MessagePack | Automatic reconnect in clients; stateful reconnect replays only across a brief drop of the same connection | Two-way apps that want groups, a client library and a transport fallback |
| gRPC server streaming | Server → client (also bidirectional) | Protobuf, binary | Application code | Service-to-service streams; browsers need gRPC-Web |
| Polling with `ETag` | Client asks | Any | Not needed | Infrequent changes, clients behind restrictive networks, simplest operations |
| Webhooks | Server → another server's URL | Any | Retries by the sender | Integrations with systems you do not host |

## Why SSE when it fits

- **Plain HTTP**: works through proxies, load balancers, CDNs and firewalls that already carry the API; it uses the same
  authentication, CORS, rate limiting and logging as the rest of the API (errors before the stream reach browsers as
  status codes).
- **Reconnection and resume are in the protocol**: the browser reconnects after a drop and sends the last event
  identifier, so the server can replay what was missed.
- **Built into .NET 10**: `TypedResults.ServerSentEvents` on the server and `SseParser` on the client; no extra package or
  protocol.
- **HTTP/2 and HTTP/3 multiplex** many streams over one connection, so many tabs and streams do not exhaust connections.

## When not to use SSE

- The client must send messages often on the same channel: an SSE stream plus a `POST` per message works for occasional
  commands, not for chat-like traffic; use WebSockets or SignalR.
- Binary payloads (audio, images): SSE is text only; Base64 adds a third to the size.
- Very high message rates per client (many per second for each client) where per-event text overhead matters.
- Clients that cannot keep a long-lived HTTP request open (some mobile background modes): use push notifications of the
  platform, or polling.

## SSE compared with SignalR

SignalR is the right choice when the application needs two-way calls, groups managed by the server, and its client
libraries. SSE is simpler when traffic is one way: no hub protocol, no negotiation request, standard HTTP semantics,
standard tooling (`curl -N` shows the stream), and **resume from `Last-Event-ID`** after any disconnection. SignalR's
stateful reconnect (`AllowStatefulReconnects` on the server, `WithStatefulReconnect` on the client) buffers messages
only across a brief drop of the same connection; it does not survive a new connection or a move to another server.
Both need a backplane for several instances; this skill uses a Valkey stream so that replay works across instances
([scaling-out.md](scaling-out.md)).
