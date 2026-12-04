# Testing

Apply the value criteria of the `dotnet-testing` skill: test the rules that can break and matter (no gaps, bounded
memory, connections that end, authorization per event), at the cheapest level that catches the bug.

## Contents
- [What to test](#what-to-test)
- [Unit tests: hub and connection policy](#unit-tests-hub-and-connection-policy)
- [Endpoint tests: reading the stream in memory](#endpoint-tests-reading-the-stream-in-memory)
- [Client tests](#client-tests)
- [Backplane tests with Valkey](#backplane-tests-with-valkey)
- [Tests that never hang](#tests-that-never-hang)
- [Manual and load checks](#manual-and-load-checks)

## What to test

| Worth a test | Level |
|---|---|
| Replay after a known position, `reset` for an unknown or evicted one, `ready` for a new client | Unit (hub) |
| A slow subscriber is disconnected and the others keep receiving | Unit (hub) |
| A user receives only their events, also in replay | Unit (hub) and endpoint |
| First event at once, heartbeat after silence, end at lifetime and on shutdown | Unit (policy, `FakeTimeProvider`) |
| Headers (`text/event-stream`, `X-Accel-Buffering`), 400 for an invalid `Last-Event-ID`, 401, 429 above the limit | Endpoint (`WebApplicationFactory`) |
| Resume from the snapshot position without a gap | Endpoint |
| Client reconnection with `Last-Event-ID`, stop on 204, retry on 503, size limit | Client against an in-memory server |
| Two instances share identifiers and replay across instances; removed entries invalidate the hub | Integration with Valkey (Docker) |

Hub tests drive concurrency step by step (publish, then read) instead of yielding and hoping the reader ran: an
earlier version that relied on `Task.Yield()` failed 3 times in 80 runs under CPU load.

Not worth a test: the formatting done by `SseFormatter`, that `TypedResults.ServerSentEvents` sets its headers, browser
reconnection itself, or event payload records without logic.

## Unit tests: hub and connection policy

`SseEventHubTests` and `SseConnectionPolicyTests` in `assets/tests`. The policy tests use `FakeTimeProvider`: calling
`MoveNextAsync()` without awaiting registers the heartbeat timer, `Advance(15 s)` fires it, and the pending call
completes with a heartbeat; advancing past the lifetime ends the stream.

## Endpoint tests: reading the stream in memory

`TestServer` (from `WebApplicationFactory`) delivers each event as it is written (verified), so a test can read a live
stream:

```csharp
HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
IAsyncEnumerator<SseItem<string>> events = SseParser.Create(await response.Content.ReadAsStreamAsync(cancellationToken))
    .EnumerateAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
```

- Publish through the application's own publisher resolved from `factory.Services` after the stream has received its
  first event (the subscription exists from then on).
- Use a unique user per test, since the hub is shared by the tests of a class.
- Disposing the response closes the stream, which exercises the unsubscribe path.

## Client tests

`SseClientTests` hosts a minimal app with `WebApplication.CreateSlimBuilder()` and `UseTestServer()`, and gives
`SseClient` the test client; endpoints return streams, 503, 204 or 404 per connection to drive the reconnection rules.
Delays are milliseconds so the tests take well under a second.

## Backplane tests with Valkey

`ValkeySseBackplaneTests` runs `valkey/valkey` with Testcontainers (Docker required), starts two backplanes on the same
stream key with separate hubs (two instances), and checks shared identifiers, cross-instance replay and backfill. Each
test uses a unique key prefix; waits poll a condition with a deadline instead of sleeping.

## Tests that never hang

A stream test that fails by waiting forever blocks the whole run. Every read in the sample tests has a deadline
(`CancelAfter(5 s)` or `WaitAsync(5 s)`), so a bug (an event that never comes, a stream that never ends) fails in
seconds with a clear message. This was checked by breaking the code on purpose: replacing the disconnect of slow
subscribers with `DropOldest` makes the overflow test fail after its 5-second deadline instead of hanging.

## Manual and load checks

- `curl -N -H "Accept: text/event-stream" -H "Cookie: ..." https://host/api/orders/events` through the real proxy chain:
  the first heartbeat must appear at once and events as they are published.
- Load: a small console program that opens N streams with `SseClient` and reports the delay between publish and
  receipt, while `dotnet-counters` watches memory, thread pool and `kestrel.active_connections`. Measure the memory per
  connection before choosing the limits.
