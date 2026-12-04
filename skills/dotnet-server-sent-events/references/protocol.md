# The event stream protocol

Defined by the WHATWG HTML Living Standard, section "Server-sent events". The media type is `text/event-stream` and
the encoding is always UTF-8.

## Contents
- [Wire format](#wire-format)
- [How a browser interprets the stream](#how-a-browser-interprets-the-stream)
- [Connection rules of browsers](#connection-rules-of-browsers)
- [What .NET 10 writes](#what-net-10-writes)
- [Designing event types and payloads](#designing-event-types-and-payloads)

## Wire format

A stream is a sequence of events separated by a blank line. Each line is `field: value` (one optional space after the
colon is removed); lines end with LF, CRLF or CR.

| Field | Meaning |
|---|---|
| `event` | The event type; without it the type is `message` |
| `data` | One line of data; several `data` lines are joined with LF |
| `id` | The last event identifier; the client sends it back in `Last-Event-ID` when it reconnects. Values containing NUL are ignored; an empty `id` resets it |
| `retry` | The reconnection delay in milliseconds (ASCII digits only) |
| `:` (a line starting with a colon) | A comment; ignored by clients |

```text
event: order-status-changed
data: {"orderId":"6f1c…","status":"Shipped"}
id: 3f9a1c2e-42

```

## How a browser interprets the stream

- An event is dispatched when the blank line arrives. If the data buffer is empty (no `data` line at all), nothing is
  dispatched. A `data:` line with an empty value produces an event with empty data.
- The `id` persists: an event without `id` keeps the previous identifier, so heartbeats without `id` do not move the
  position.
- `onmessage` receives only events of type `message`; events with other types reach only
  `addEventListener(type, ...)`. A heartbeat with its own type is therefore invisible to code that does not listen for it.
- The identifier is "essentially any UTF-8 string without NUL, LF or CR"; servers should issue short opaque identifiers.

## Connection rules of browsers

| Situation | Browser behavior |
|---|---|
| Response 200 with `Content-Type: text/event-stream` | Opens (`open` event) and reads |
| Response with any other status (204, 401, 403, 404, 429, 500, 503...) or another content type | **Fails the connection**: `error` event, `readyState` becomes `CLOSED`, **no automatic reconnection** |
| 204 No Content | The documented way to tell a client to stop reconnecting |
| Network error, or the server ends the response normally | Reconnects after the reconnection time (`retry`, or a browser default of a few seconds), with `Last-Event-ID` when it has one; browsers may add backoff |
| 301 or 307 redirect | Followed |
| Caching | The request uses cache mode `no-store` |
| HTTP/1.1 | Browsers allow about six connections per origin, shared by all tabs; each open stream holds one. HTTP/2 and HTTP/3 multiplex streams and remove this limit in practice |

Consequence for servers: a transient failure answered with 503 stops a browser client for good unless the page handles
`CLOSED` and reconnects itself ([clients.md](clients.md#browser-eventsource)).

## What .NET 10 writes

Verified by running `TypedResults.ServerSentEvents` on the .NET 10 SDK:

```text
event: heartbeat
data: 
retry: 5231

data: a
data: b

```

- Fields are written as `event`, `data` (one line per line of the data, so multi-line data is safe), `id`, `retry`.
- `SseFormatter` cannot write comment lines; heartbeats are therefore events of their own type with empty data.
- `SseItem<T>` rejects event types and identifiers that contain line breaks (`ArgumentException`).
- Headers: `Content-Type: text/event-stream`, `Cache-Control: no-cache,no-store`, `Pragma: no-cache`,
  `Content-Encoding: identity`; the response is chunked on HTTP/1.1.

## Designing event types and payloads

- Event types are kebab-case nouns in the past tense for facts (`order-status-changed`) and are part of the API
  contract: add new types instead of changing the meaning of existing ones; clients ignore types they do not know.
- Keep payloads small: identifiers and the changed fields, not whole documents; the client fetches more over the API
  when it needs it. Small events keep the replay window and per-subscriber buffers cheap.
- Version a payload by adding fields; for incompatible changes publish a new event type during the transition.
- Never put secrets or data of other users in an event; the audience filter decides who receives it
  ([security.md](security.md)).
