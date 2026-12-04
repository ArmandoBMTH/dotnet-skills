# Validating events, messages and webhooks

## Contents
- [Why messages are different](#why-messages-are-different)
- [Pipeline of a consumer](#pipeline-of-a-consumer)
- [Envelope checks](#envelope-checks)
- [Strict or tolerant deserialization](#strict-or-tolerant-deserialization)
- [Schema versions](#schema-versions)
- [Permanent and transient failures](#permanent-and-transient-failures)
- [Idempotency and ordering](#idempotency-and-ordering)
- [Webhooks](#webhooks)
- [Validating before publishing](#validating-before-publishing)
- [Partner contracts with JSON Schema](#partner-contracts-with-json-schema)
- [Libraries](#libraries)

## Why messages are different

- There is no client waiting for a 400: an invalid message must be **set aside** (dead-letter
  queue, parking table) with a reason, and the consumer must continue with the next one.
- A message is **retried** by default: a validation failure retried forever blocks the queue or
  burns the retry budget (a poison message).
- Producers and consumers **deploy independently**: the consumer receives versions older and
  newer than its own code.
- Messages can be **duplicated, delayed, reordered or replayed**.

## Pipeline of a consumer

```text
Authenticity (broker credentials, webhook signature)
  → Envelope (id, type, version, content type, size, timestamps)      → permanent failure: dead-letter
  → Strict deserialization (types, required members, unknown members) → permanent failure: dead-letter
  → Payload rules (FluentValidation, same codes as HTTP)              → permanent failure: dead-letter
  → Deduplication (message id already processed?)                    → acknowledge without processing
  → Handler (state rules, persistence)                                → business failure: record or compensate
                                                                       → transient exception: retry
```

`InboundMessageValidator` in `assets/code/Messaging` covers the envelope, deserialization and
payload steps:

```csharp
public sealed class OrderPlacedConsumer(
    InboundMessageValidator inboundValidator,
    IValidator<OrderPlaced> payloadValidator,
    OrderPlacedHandler handler,
    ILogger<OrderPlacedConsumer> logger)
{
    private static readonly MessageContract<OrderPlaced> s_contract = new()
    {
        MessageType = "orders.order-placed",
        SupportedVersions = FrozenSet.Create(1, 2),
        SerializerOptions = MessageSerialization.Tolerant,
        MaxAge = TimeSpan.FromDays(7),
    };

    public async Task<MessageDisposition> ConsumeAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        Result<OrderPlaced> message = await inboundValidator.ValidateAsync(envelope, s_contract, payloadValidator, cancellationToken);
        if (message.IsFailure)
        {
            string codes = string.Join(',', message.Errors.Select(error => error.Code));

            // An identifier that failed validation may contain line breaks: never write it to the log.
            string? safeId = message.Errors.Contains(MessageErrors.InvalidMessageId) ? null : envelope.MessageId;
            ConsumerLog.Rejected(logger, safeId, codes);
            return MessageDisposition.DeadLetter(codes);
        }

        Result handled = await handler.HandleAsync(message.Value, cancellationToken);
        return handled.IsSuccess ? MessageDisposition.Complete : MessageDisposition.DeadLetter(handled.Error.Code);
    }
}
```

`MessageDisposition` stands for whatever the transport offers: `DeadLetterMessageAsync` in Azure
Service Bus, `BasicRejectAsync(deliveryTag, requeue: false)` with a dead-letter exchange in
RabbitMQ.Client 7, a dead-letter
topic in Kafka, or the error queue of Wolverine or Rebus. Transient exceptions (database
timeouts, network errors) are not caught here: the retry policy of the transport handles them.

## Envelope checks

| Check | Error code | Why |
|---|---|---|
| Message id present, ≤ 128 safe characters | `Message.InvalidId` | Deduplication key; it also reaches logs |
| Message type equals the contract | `Message.UnexpectedType` | A topic or queue can carry several types; routing mistakes |
| Schema version supported | `Message.UnsupportedVersion` | See [Schema versions](#schema-versions) |
| Content type `application/json` or a `+json` type such as `application/cloudevents+json`; `charset`, if present, is `utf-8` | `Message.UnsupportedContentType` | Do not guess the format or the encoding; a UTF-8 byte order mark at the start of the body is tolerated |
| Body not empty and ≤ maximum | `Message.InvalidBodySize` | Memory and CPU limits before parsing |
| Send time not in the future beyond the clock skew | `Message.SentInFuture` | Forged or misconfigured producers |
| Send time not older than the maximum age | `Message.Expired` | Replays and outdated commands (prices, quotes) |

`MessageContract<T>` rejects impossible limits when it is created (zero body size, negative clock
skew or maximum age), and the time checks cannot overflow, so a configuration mistake fails at
startup instead of looking like a transient error on every message.

Map the transport properties to `MessageEnvelope` in a small adapter per broker. When producers
follow CloudEvents, use `id`, `type`, `dataschema` or a version extension, `datacontenttype` and
`time`.

## Strict or tolerant deserialization

| Producer | Options | Reason |
|---|---|---|
| Partners, webhooks, public sources | `MessageSerialization.Strict` (unknown members rejected) | You cannot know what an unknown member means; reject and investigate |
| Internal services that deploy independently | `MessageSerialization.Tolerant` (unknown members ignored) | Producers add optional members without breaking consumers (tolerant reader) |

Both option sets use camel case, strict numbers, required constructor parameters, nullable
annotations, no duplicate members and a maximum depth of 32. `Strict` also matches member names
case-sensitively (`OrderId` does not bind `orderId`); `Tolerant` keeps the case-insensitive
matching of the web defaults. `JsonSerializerOptions.Strict` is
not used because it expects PascalCase member names. For Native AOT or trimming, build the
contract with a `JsonSerializerContext` and pass its options.

A polymorphic payload without a valid type discriminator makes System.Text.Json throw
`NotSupportedException` instead of `JsonException`; the validator treats both as `Message.Malformed`,
so neither is retried.

`JsonException` messages can contain fragments of the payload. The validator keeps only the JSON
path (`Message.Malformed` with property `lines[0].quantity`), so the dead-letter reason and the
logs contain no personal data.

## Schema versions

- Put the version in the envelope (header or CloudEvents attribute), not only in the body, so the
  consumer can reject it before deserializing.
- **Additive changes** (a new optional member) keep the version; tolerant consumers ignore the
  member until they need it.
- **Breaking changes** (renamed, removed or retyped members, new required members, changed
  meaning) need a new version. The consumer supports the old and the new version during the
  migration, with one payload type per version or an upcaster that converts old to new.
- An unsupported version is a permanent failure for **this** consumer version. Dead-letter it and
  replay it after the consumer is deployed with support.

## Permanent and transient failures

| Failure | Kind | Action |
|---|---|---|
| Envelope, deserialization or payload validation | Permanent | Dead-letter with the codes; never retry |
| Business rule (order already canceled, unknown customer) | Permanent for this message | Dead-letter or record and acknowledge, as the process requires; consider a compensating message |
| Database deadlock, timeout, broker unavailable | Transient | Retry with backoff, then dead-letter after the limit |
| Bug (exception in the handler) | Unknown | Retry a few times, then dead-letter; alert |

Log the message id, type, version and codes; never the payload when it may contain personal data.

## Idempotency and ordering

- Deduplicate by message id **after** validation: an invalid message must not consume the id.
- Record the processed id in the same transaction as the state change (inbox table with a unique
  index), so that a redelivery after a crash is detected.
- When order matters, carry a sequence number or the aggregate version and reject or park older
  messages; a timestamp alone is not a reliable order.

## Webhooks

A webhook is an HTTP request **and** a message:

1. Read the raw body with a size limit.
2. Verify the signature over the raw bytes (HMAC with the shared secret,
   `CryptographicOperations.FixedTimeEquals`) and the timestamp tolerance, **before** parsing
   (see the `dotnet-owasp-security` skill).
3. Map the headers to `MessageEnvelope` and run `InboundMessageValidator` with
   `MessageSerialization.Strict`.
4. Store the event (inbox) and answer 2xx quickly; process it asynchronously.
5. Answer 400 only for requests that fail authenticity or validation; the provider will stop
   retrying them. Answer 5xx for transient failures so that the provider retries.

## Validating before publishing

- The producer validates its own messages with the same validator before writing them to the
  outbox: a bug must fail in the producer's tests and logs, not in every consumer.
- Publish only DTOs designed as contracts, never entities.
- Include the envelope metadata (id, type, version, time) when publishing.

## Partner contracts with JSON Schema

When a partner defines the payload with JSON Schema, validate the raw JSON against it before
deserializing:

```csharp
JsonSchema schema = await JsonSchema.FromJsonAsync(schemaJson, cancellationToken);
ICollection<ValidationError> schemaErrors = schema.Validate(Encoding.UTF8.GetString(envelope.Body.Span));
if (schemaErrors.Count > 0)
{
    return Result<PartnerShipment>.Failure(
        schemaErrors.Select(error => Error.Validation("Message.Schema", "The payload does not match the partner schema.", error.Path)));
}
```

- `NJsonSchema` (MIT; depends on `Newtonsoft.Json`, also MIT) reads and validates JSON Schema
  draft 4 and later. Confirm that the keywords the partner schema uses are supported, load the
  schema once and reuse it.
- `JsonSchema.Net` 9.x is no longer under a permissive license (see [libraries.md](libraries.md));
  do not add or upgrade it.
- Schema validation does not replace the business rules: run the FluentValidation validator after
  deserializing.

## Libraries

| Need | Allowed option |
|---|---|
| Transport SDKs | `Azure.Messaging.ServiceBus` (MIT), `RabbitMQ.Client` (Apache-2.0 or MPL-2.0, choose Apache-2.0), `Confluent.Kafka` (Apache-2.0), `AWSSDK.SQS` (Apache-2.0) |
| Messaging frameworks | `WolverineFx` (MIT), `Rebus` (MIT) |
| Payload rules | `FluentValidation` (Apache-2.0) |
| JSON Schema | `NJsonSchema` (MIT) |

Do not add MassTransit 9 or later or NServiceBus: their licenses are commercial. Check every
version with the `check-licenses.sh` script of the `csharp-design-patterns` skill.
