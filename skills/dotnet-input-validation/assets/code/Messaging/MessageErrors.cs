using MyApp.Results;

namespace MyApp.Validation.Messaging;

/// <summary>
/// Provides the errors of an inbound message that fails the envelope or deserialization checks.
/// </summary>
/// <remarks>
/// Every one of them is permanent: retrying the same message produces the same error, so the consumer sends it to
/// the dead-letter queue with the code as the reason.
/// </remarks>
public static class MessageErrors
{
    /// <summary>
    /// The error for a missing or malformed message identifier.
    /// </summary>
    public static readonly Error InvalidMessageId =
        Error.Validation("Message.InvalidId", "The message identifier is missing or malformed.", "messageId");

    /// <summary>
    /// The error for a message of a type the consumer does not handle.
    /// </summary>
    public static readonly Error UnexpectedType =
        Error.Validation("Message.UnexpectedType", "The consumer does not handle this message type.", "messageType");

    /// <summary>
    /// The error for a payload version the consumer cannot process.
    /// </summary>
    public static readonly Error UnsupportedVersion =
        Error.Validation("Message.UnsupportedVersion", "The payload version is not supported.", "schemaVersion");

    /// <summary>
    /// The error for a body that is not JSON.
    /// </summary>
    public static readonly Error UnsupportedContentType =
        Error.Validation("Message.UnsupportedContentType", "The message body must be UTF-8 application/json or a +json media type.", "contentType");

    /// <summary>
    /// The error for an empty body or a body larger than the contract allows.
    /// </summary>
    public static readonly Error InvalidBodySize =
        Error.Validation("Message.InvalidBodySize", "The message body is empty or larger than allowed.", "body");

    /// <summary>
    /// The error for a missing send time when the contract requires it.
    /// </summary>
    public static readonly Error MissingSentAt =
        Error.Validation("Message.MissingSentAt", "The message does not state when it was sent.", "sentAt");

    /// <summary>
    /// The error for a send time beyond the tolerated clock difference.
    /// </summary>
    public static readonly Error SentInFuture =
        Error.Validation("Message.SentInFuture", "The message send time is in the future.", "sentAt");

    /// <summary>
    /// The error for a message older than the contract allows.
    /// </summary>
    public static readonly Error Expired =
        Error.Validation("Message.Expired", "The message is older than allowed.", "sentAt");

    /// <summary>
    /// Creates the error for a body that does not deserialize into the contract.
    /// </summary>
    /// <param name="jsonPath">The JSON path where deserialization failed, if known.</param>
    /// <returns>The error, with the path as the property and without the rejected content.</returns>
    public static Error Malformed(string? jsonPath) =>
        Error.Validation("Message.Malformed", "The message body does not match the contract.", jsonPath ?? "body");
}
