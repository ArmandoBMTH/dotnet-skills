# Fan-out, backpressure and memory

## Contents
- [One producer, many readers](#one-producer-many-readers)
- [How SseEventHub works](#how-sseeventhub-works)
- [Slow subscribers](#slow-subscribers)
- [Resuming without gaps](#resuming-without-gaps)
- [Filters and audiences](#filters-and-audiences)
- [Memory budget](#memory-budget)
- [Allocation and CPU per event](#allocation-and-cpu-per-event)
- [Metrics](#metrics)

## One producer, many readers

Events are produced once, where the change happens, after it is committed (an Outbox when the change and the
notification must be atomic: the `csharp-design-patterns` skill). Every connection reads from a shared hub; no
connection queries the database or calls another service on its own.

```text
write → commit → hub.Publish (serialize once) → [replay window] → bounded buffer per subscriber → response
```

## How SseEventHub works

- `Publish(type, data, audience)` assigns `"{random process prefix}-{sequence}"`, appends to a ring buffer of
  `ReplayCapacity` events, and writes the same `SseEvent` instance to the buffer of each matching subscriber with a
  non-blocking `TryWrite`. A publisher never waits for a client.
- `StreamAsync(lastEventId, filter)` subscribes when the response starts and unsubscribes when it ends.
- Publish, subscribe and replay run under one `System.Threading.Lock`, so a subscriber that joins during a publish
  neither misses nor duplicates that event. The lock covers only in-memory work proportional to the number of
  subscribers; filters run under it, so they must be cheap, free of I/O and must not throw.
- One hub per stream, registered as a keyed singleton: `AddSseEventHub("orders")`.

## Slow subscribers

A subscriber that reads slower than events are published fills its buffer. Choices:

| Strategy | Effect | Verdict |
|---|---|---|
| Unbounded buffer | Memory grows without limit; one stalled client can exhaust the process | Never |
| Block the publisher | One slow client delays every client | Never |
| Drop the oldest (`DropOldest`) or newest | Silent gaps the client cannot detect | Never for state changes |
| **Disconnect the subscriber** | Its stream ends after the buffered events; the client reconnects with its last identifier and replays from the window | **Kit default** |

`SubscriberBufferCapacity` (256) bounds memory per subscriber; `OverflowCount` and the
`myapp.sse.overflow_disconnects` metric show how often it happens. Frequent overflows mean clients are too slow or
events too frequent: coalesce updates (publish the latest state of an entity at most every N milliseconds) before
raising the buffer.

## Resuming without gaps

| Client situation | Server response |
|---|---|
| First connection without a position | `ready` event whose `id` is the current position, then live events |
| First connection with the position returned by the snapshot endpoint (`?lastEventId=`) | Events after that position, then live events |
| Reconnection with `Last-Event-ID` inside the replay window, or just before its oldest event | Events after it, filtered for this subscriber |
| Position equal to the latest event (including the `ready` position before any event) | Live events only |
| Position ahead of this instance (backplane, `IsAfter` set) | Live events after that position; the ones the client has are skipped |
| Position older than the window, from another process, from before a preload or an invalidation, or unknown | `reset` event (with the current position as `id`): the client reloads its state |

The snapshot position is what prevents the classic gap between "load the data" and "open the stream": the API that
returns the data also returns `hub.LastEventId` read **before** the data was loaded, so an event published in between is
replayed (the client applies events idempotently, since one may already be reflected in the snapshot).

Replay window sizing: `ReplayCapacity ≥ events per second × longest disconnection you want to bridge`. For 20 events/s
and 60 s, 1200 events; beyond it, clients reload, which is correct but costs a snapshot request.

## Filters and audiences

- `SseEvent.Audience` carries the key of the receivers (a user, tenant or group identifier) or `null` for everyone.
- The endpoint passes a filter built from the authenticated user; replay applies the same filter.
- For many groups per user, precompute the user's group keys once per connection into a `HashSet<string>` and test
  `Audience` against it; do not query anything inside the filter.
- Large numbers of distinct private streams (one per job) can use one hub with the job identifier as audience, or a
  hub per stream type; avoid creating a hub per entity.

## Memory budget

Estimate per instance:

```text
replay window   = ReplayCapacity × average event size (strings are shared, stored once)
per subscriber  = buffered events (references only) + iterator and channel (~1–2 KB) + Kestrel connection buffers
total           = replay window × streams + max subscribers × per-subscriber cost
```

The events themselves are shared: a buffer holds references, so 10 000 subscribers that all have 256 buffered events
reference the same strings. The ceiling that matters is the number of open connections: cap it with a concurrency
limiter and `MaxConcurrentConnections`, and measure under load with the `csharp-algorithm-complexity` skill (memory
diagnoser, `dotnet-counters`).

## Allocation and CPU per event

- Serialize once with a source-generated `JsonSerializerContext`; never per subscriber.
- `SseItem<string>` is a struct; `SseFormatter` writes through pooled buffers.
- Publishing costs O(subscribers) filter calls and channel writes; at very large subscriber counts, shard subscribers by
  audience (a dictionary from audience to subscribers) so a private event touches only its own subscribers.
- Per connection there are two timers: the lifetime timer, and the heartbeat wait, created only while the stream is silent.

## Metrics

`SseMetrics` (meter `MyApp.ServerSentEvents`, enable it with `AddMeter`) reports `myapp.sse.subscribers` and
`myapp.sse.overflow_disconnects` per stream. Kestrel's own metrics (`kestrel.active_connections`) and the rate
limiter's metrics complete the picture. Alert on overflows and on subscribers near the limit.
