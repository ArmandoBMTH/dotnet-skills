namespace MyApp.Validation.Messaging;

/// <summary>
/// Represents an inbound message as the transport delivers it, before it is trusted.
/// </summary>
/// <remarks>
/// Map the properties of the broker message (headers, application properties or CloudEvents attributes) to this
/// type in the consumer adapter. Every value is untrusted until <see cref="InboundMessageValidator"/> accepts it.
/// </remarks>
/// <param name="MessageId">The identifier the producer assigned, used for deduplication.</param>
/// <param name="MessageType">The logical type of the message, for example <c>orders.order-placed</c>.</param>
/// <param name="SchemaVersion">The version of the payload contract.</param>
/// <param name="ContentType">The media type of the body, for example <c>application/json</c>.</param>
/// <param name="SentAt">The time the producer sent the message, when the transport provides it.</param>
/// <param name="Body">The raw body.</param>
public sealed record MessageEnvelope(
    string? MessageId,
    string? MessageType,
    int? SchemaVersion,
    string? ContentType,
    DateTimeOffset? SentAt,
    ReadOnlyMemory<byte> Body);
