# Server endpoints

## Contents
- [TypedResults.ServerSentEvents](#typedresultsserversentevents)
- [Writing the source](#writing-the-source)
- [Before the first byte: validation, authorization, errors](#before-the-first-byte-validation-authorization-errors)
- [Errors during the stream](#errors-during-the-stream)
- [Controllers](#controllers)
- [OpenAPI](#openapi)
- [Streaming generated text](#streaming-generated-text)

## TypedResults.ServerSentEvents

New in ASP.NET Core 10 (`Microsoft.AspNetCore.Http`), returns `ServerSentEventsResult<T>`:

| Overload | Use |
|---|---|
| `ServerSentEvents<T>(IAsyncEnumerable<SseItem<T>> values)` | **Default**: each item carries its type, `id` and optional `retry` |
| `ServerSentEvents<T>(IAsyncEnumerable<T> values, string? eventType = null)` | Simple streams without identifiers (no resume) |
| `ServerSentEvents(IAsyncEnumerable<string> values, string? eventType = null)` | Raw strings |

Serialization: `string` data is written as is; `byte[]` as raw bytes; any other type is serialized with the JSON
options configured for the application (`ConfigureHttpJsonOptions`). The kit publishes `SseItem<string>` with JSON
serialized **once** by the publisher (source generation), because the same event goes to every subscriber.

What the result does (from the .NET 10 source, verified by running it): sets `text/event-stream`,
`Cache-Control: no-cache,no-store`, `Pragma: no-cache`, `Content-Encoding: identity` (so the response compression
middleware skips it), disables response buffering, writes and sends each event as soon as it is produced, passes
`HttpContext.RequestAborted` to the enumeration, and adds metadata that makes cookie authentication answer 401 instead
of redirecting to a login page. The status is always 200.

It does **not** send the headers until the first event, and does not add `X-Accel-Buffering`: the kit's
`SseConnectionPolicy` writes an immediate first event and `.WithServerSentEvents()` adds the header and disables the
request timeout ([connections-and-lifetime.md](connections-and-lifetime.md)).

## Writing the source

```csharp
private static async IAsyncEnumerable<SseItem<JobProgress>> ProgressAsync(
    Guid jobId,
    JobProgressReader reader,
    [EnumeratorCancellation] CancellationToken cancellationToken = default)
{
    await foreach (JobProgress progress in reader.ReadAsync(jobId, cancellationToken))
    {
        yield return new SseItem<JobProgress>(progress, "job-progress") { EventId = progress.Sequence.ToString(CultureInfo.InvariantCulture) };
    }
}
```

- `[EnumeratorCancellation]` on the token parameter: the result enumerates with `RequestAborted`, which reaches the
  source only through this attribute. Without it a disconnected client keeps the iterator running.
- The source must **observe the token** in every wait; `SseConnectionPolicy` waits for a pending read after cancelling
  it.
- **Never poll a database per connection** (`while (true) { query; await Task.Delay(...) }`): with N clients it runs N
  queries per interval. Publish events once from where the change happens (after commit) to a hub that all connections
  read ([fan-out-and-memory.md](fan-out-and-memory.md)).
- Do not inject a scoped `DbContext` into a stream endpoint to use during the stream: it lives as long as the
  connection (minutes or hours), holds a pooled connection and is not thread-safe. Read what you need before the stream
  starts, or create a short-lived context per read with `IDbContextFactory<T>` (the `entity-framework-core` skill).
- Do not capture `HttpContext` in work that outlives the request.

## Before the first byte: validation, authorization, errors

Everything that can fail with a 4xx must happen before returning the result. Use a union return type so the endpoint
can answer an error with Problem Details (the `dotnet-problem-details` skill):

```csharp
private static async Task<Results<ServerSentEventsResult<string>, ValidationProblem, NotFound>> StreamJobAsync(
    Guid jobId, HttpRequest request, ClaimsPrincipal user, JobStore jobs,
    [FromKeyedServices("jobs")] SseEventHub hub, SseConnectionPolicy connectionPolicy, CancellationToken cancellationToken)
{
    // Authorize before validating; another user's job is 404, so its existence is not revealed (dotnet-owasp-security).
    Job? job = await jobs.FindAsync(jobId, cancellationToken);
    if (job is null || job.OwnerId != (user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier)))
    {
        return TypedResults.NotFound();
    }

    if (!LastEventId.TryRead(request, out string? lastEventId))
    {
        return LastEventId.ToValidationProblem(request);
    }

    // The handler's token is RequestAborted: forwarding it is equivalent to what the result passes when it enumerates.
    string audience = jobId.ToString("N");
    return TypedResults.ServerSentEvents(connectionPolicy.Apply(
        hub.StreamAsync(lastEventId, sseEvent => sseEvent.Audience == audience, cancellationToken), cancellationToken));
}
```

With the `csharp-result-pattern` kit, run the checks as a `Result` and translate the failures with
`ResultHttpExtensions.ToValidationProblem(errors)` or `ToProblem(errors)`, or write an extension that returns
`Results<ServerSentEventsResult<string>, ValidationProblem, ProblemHttpResult>`, as that skill prescribes for success
responses other than `Ok`; `ToHttpResult()` itself cannot return a stream. Only the success branch returns the stream.

Error bodies reach .NET clients that accept `application/problem+json` (`SseClient` does). A browser `EventSource` sends
only `Accept: text/event-stream`, so it gets the status code: status code pages answer `text/plain`, the rate limiter's
Problem Details writer writes nothing, and a `ValidationProblem` falls back to JSON without `traceId` (verified). Design
browser clients around status codes.

## Errors during the stream

After the first event the status is 200 and cannot change.

- An **expected** end (the job finished, access revoked) is an event (`job-completed`, `access-revoked`) followed by the
  end of the stream. To stop the browser from reconnecting, the next connection attempt answers 204 (or 403/404, which
  also stop it).
- An **unexpected** exception aborts the response; ASP.NET Core logs it and the client reconnects with its last
  identifier. Never write exception details into an event.
- The audience of an event must be decided when it is published, not by catching errors per connection.

## Controllers

`ServerSentEventsResult<T>` implements `IResult`, which MVC actions can return on .NET 10:

```csharp
[HttpGet("events")]
public IResult Events([FromKeyedServices("orders")] SseEventHub hub, SseConnectionPolicy connectionPolicy) =>
    LastEventId.TryRead(Request, out string? lastEventId)
        ? TypedResults.ServerSentEvents(connectionPolicy.Apply(hub.StreamAsync(lastEventId)))
        : LastEventId.ToValidationProblem(Request);
```

Apply the same conventions as attributes: `[DisableRequestTimeout]`, `[EnableRateLimiting("...")]`, and set
`X-Accel-Buffering` in the action before returning.

## OpenAPI

`ServerSentEventsResult<T>` adds `200` with content type `text/event-stream` and schema `SseItem<T>`. Describe the event
types and their payloads in the endpoint description (`.WithDescription(...)`), since OpenAPI has no standard way to
list them, and declare the error responses (400, 401, 403, 429) as in the `dotnet-problem-details` skill.

## Streaming generated text

For text produced incrementally (for example tokens from a language model), stream one event per chunk with a type such
as `delta`, then a final `done` event with usage or identifiers. Give the stream a request-scoped identifier and keep
the generated chunks for a short time if resume is required; otherwise let the client retry the whole request. Cancel
the upstream generation when `RequestAborted` fires, so a closed tab stops consuming resources.
