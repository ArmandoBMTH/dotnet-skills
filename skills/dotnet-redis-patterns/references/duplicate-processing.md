# Avoiding duplicate processing

Retries, redeliveries, double clicks and failovers make the same request or message arrive more
than once. Exactly-once delivery does not exist in general; exactly-once **effect** is built with
idempotency and database constraints.

## Contents
- [Idempotency keys](#idempotency-keys)
- [HTTP endpoints](#http-endpoints)
- [Message consumers](#message-consumers)
- [Distributing work](#distributing-work)
- [Scheduled jobs](#scheduled-jobs)
- [Choosing](#choosing)

## Idempotency keys

The IETF HTTPAPI draft "The Idempotency-Key HTTP Header Field" (draft-09, November 2026; not yet an
RFC) defines the client side: the client sends a unique key (a UUID) per logical operation and reuses
it on retries. Servers should answer:

| Situation | Status |
|---|---|
| Key required but missing | 400 |
| Same key, still processing | 409 |
| Same key, different payload | 422 |
| Same key, completed | The stored response |

`RedisIdempotencyStore` (in `assets/code/Idempotency`) implements the server side atomically (one Lua
script, covered by the integration tests):

| Call | Effect |
|---|---|
| `BeginAsync(scope, key, fingerprint, processingTimeout)` | `Started` with an attempt token (run it), `InProgress`, `Completed` (with the stored response) or `KeyReused` |
| `CompleteAsync(scope, key, fingerprint, attemptToken, response, retention)` | Stores the response if this attempt still owns the record; `false` means the record expired and another attempt may have run (log it) |
| `AbandonAsync(scope, key, fingerprint, attemptToken)` | Removes this attempt's "in progress" record after a failure so a retry can run; never another attempt's |

The processing timeout expires the "in progress" state if the instance dies; the retention (for
example 24 hours) is how long duplicates are recognized, and should be documented for clients.

## HTTP endpoints

```csharp
// The stored response keeps the status code, so a duplicate gets exactly what the first request got.
public sealed record StoredPaymentResponse(int StatusCode, PaymentDto Body);

app.MapPost("/api/payments", async Task<IResult> (
    [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
    CreatePaymentRequest request,
    RedisIdempotencyStore idempotency,
    CreatePaymentHandler handler,
    CancellationToken cancellationToken) =>
{
    // IdempotencyKey.IsValid: the header check of the dotnet-input-validation skill (HTTP reference).
    if (idempotencyKey is null || !IdempotencyKey.IsValid(idempotencyKey))
    {
        return Result.Failure(IdempotencyErrors.KeyRequired).ToHttpResult();
    }

    string fingerprint = RedisIdempotencyStore.Fingerprint(JsonSerializer.SerializeToUtf8Bytes(request));
    IdempotencyCheck check = await idempotency.BeginAsync("create-payment", idempotencyKey, fingerprint, TimeSpan.FromMinutes(2), cancellationToken);
    switch (check.Status)
    {
        case IdempotencyStatus.Completed:
            StoredPaymentResponse stored = JsonSerializer.Deserialize<StoredPaymentResponse>(check.StoredResponse!)!;
            return TypedResults.Json(stored.Body, statusCode: stored.StatusCode);
        case IdempotencyStatus.InProgress:
            return Result.Failure(IdempotencyErrors.InProgress).ToHttpResult();
        case IdempotencyStatus.KeyReused:
            return Result.Failure(IdempotencyErrors.KeyReused).ToHttpResult();
    }

    string attemptToken = check.AttemptToken!;
    bool finished = false;
    try
    {
        Result<PaymentDto> result = await handler.HandleAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            // The failure is not stored: the client may fix the request and retry with the same key.
            return result.ToHttpResult();
        }

        string response = JsonSerializer.Serialize(new StoredPaymentResponse(StatusCodes.Status201Created, result.Value));
        finished = await idempotency.CompleteAsync("create-payment", idempotencyKey, fingerprint, attemptToken, response, TimeSpan.FromHours(24));
        return TypedResults.Created($"/api/payments/{result.Value.Id}", result.Value);
    }
    finally
    {
        // A failure or an exception frees the key for a retry instead of answering 409 until the timeout.
        if (!finished)
        {
            await idempotency.AbandonAsync("create-payment", idempotencyKey, fingerprint, attemptToken);
        }
    }
});
```

- Errors go through `IdempotencyErrors` and `ToHttpResult()`: 400 `Idempotency.KeyRequired`, 409
  `Idempotency.InProgress`, 422 `Idempotency.KeyReused`, with `errorCodes` (the
  `dotnet-problem-details` skill).
- `CompleteAsync` returning `false` means this attempt's record expired while it ran and another
  attempt may have started: keep the processing timeout above the longest expected run and log it.

- Validate the key like any header (length and characters; the `dotnet-input-validation` skill).
- Scope keys per operation and, for multi-tenant APIs, per client or tenant.
- The response stored must not contain secrets; keep it small.
- Redis makes the duplicate cheap to detect; when the operation writes to the database, also store
  the key in a table with a **unique index** in the same transaction, so a duplicate fails even if
  the Redis record was lost.

## Message consumers

Messages arrive at least once. Use the message identifier as the idempotency key:

1. Validate the message (the `dotnet-input-validation` skill, event reference).
2. `BeginAsync("order-placed", messageId, fingerprint, timeout)`: `Completed` → acknowledge and skip;
   `InProgress` → leave it for redelivery later.
3. Process and, in the same database transaction, insert `messageId` into an inbox table with a
   unique index; a duplicate insert means "already processed".
4. `CompleteAsync` with the attempt token, and acknowledge.

## Distributing work

| Mechanism | Guarantee | When |
|---|---|---|
| Database queue: `SELECT ... FOR UPDATE SKIP LOCKED` (PostgreSQL), `UPDLOCK, READPAST, ROWLOCK` (SQL Server) | A row is taken by one worker inside a transaction; released on rollback | Work items already live in the database; no extra infrastructure |
| Redis Streams consumer groups (`XREADGROUP`, `XACK`, `XAUTOCLAIM`) | At-least-once: each entry goes to one consumer; unacknowledged entries can be reclaimed after an idle time | High-throughput queues on Valkey |
| A message broker (the `dotnet-input-validation` skill, events) | At-least-once with dead-lettering | Cross-service events |

```sql
-- PostgreSQL: each worker takes up to 10 pending jobs that nobody else holds.
SELECT id, payload FROM jobs
WHERE status = 'pending'
ORDER BY created_at
LIMIT 10
FOR UPDATE SKIP LOCKED;

-- SQL Server: the same with table hints (UPDLOCK is required under READ_COMMITTED_SNAPSHOT).
SELECT TOP (10) Id, Payload FROM Jobs WITH (UPDLOCK, READPAST, ROWLOCK)
WHERE Status = 'Pending'
ORDER BY CreatedAt;
```

Redis Streams essentials:

- `XREADGROUP GROUP workers {consumer} ... STREAMS jobs >` delivers entries never delivered to the
  group; each goes to one consumer and stays in its pending list until `XACK`.
- `XAUTOCLAIM jobs workers {consumer} {min-idle-ms} 0` reassigns entries a crashed consumer never
  acknowledged; the delivery counter grows on each claim; move entries above a limit to a
  dead-letter stream.
- Processing is at-least-once: consumers are idempotent.
- Asynchronous replication can lose recent entries on failover; the database queue is safer for
  business-critical work.

## Scheduled jobs

Every instance runs the same scheduler; only one should run each occurrence:

- Take a lock per occurrence (`report:2026-12-01`) with `TryAcquireAsync(..., waitTime: TimeSpan.Zero)`.
- Record completion of the occurrence in the database (unique key on the occurrence), so a run after a
  lost lock or crash detects that it already ran.

## Choosing

| Problem | Solution |
|---|---|
| A client retries a POST | `Idempotency-Key` + `RedisIdempotencyStore` + unique key in the database |
| A broker redelivers a message | Message id as idempotency key + inbox table |
| Several instances poll the same work | Database queue with `SKIP LOCKED`/`READPAST` |
| Several instances run the same cron job | Lock per occurrence + completion record |
| Two users act on the same record | Resource claim + concurrency token ([resource-claims.md](resource-claims.md)) |
