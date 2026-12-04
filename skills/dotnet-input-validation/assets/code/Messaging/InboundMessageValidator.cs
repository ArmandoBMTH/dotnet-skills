using System.Net.Mime;
using System.Text.Json;
using FluentValidation;
using MyApp.Results;

namespace MyApp.Validation.Messaging;

/// <summary>
/// Validates an inbound message in the order that keeps the consumer safe: envelope, size, strict
/// deserialization and finally the payload rules.
/// </summary>
/// <remarks>
/// <para>
/// Payload error codes use the name of the payload type as their prefix, the same codes the validator
/// produces at the HTTP boundary.
/// </para>
/// <para>
/// A failure is permanent by definition: the consumer must not retry it. Send the message to the dead-letter queue
/// with the error codes as the reason and acknowledge it. Transient failures (database or network) are not
/// detected here; they surface later, in the handler, as exceptions that the retry policy handles.
/// </para>
/// <para>
/// Authenticity is checked before this class runs: broker authentication for internal queues, the signature and
/// timestamp of the request for webhooks (see the <c>dotnet-owasp-security</c> skill).
/// </para>
/// </remarks>
/// <param name="timeProvider">The clock used to check the send time.</param>
public sealed class InboundMessageValidator(TimeProvider timeProvider)
{
    private const int MaxMessageIdLength = 128;

    private static readonly byte[] s_utf8ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Validates the envelope, deserializes the body with the contract options and runs the payload validator.
    /// </summary>
    /// <typeparam name="T">The type of the payload.</typeparam>
    /// <param name="envelope">The message as the transport delivered it.</param>
    /// <param name="contract">What the consumer accepts for this message type.</param>
    /// <param name="payloadValidator">The validator of the payload, or <see langword="null"/> when deserialization is enough.</param>
    /// <param name="cancellationToken">A token to cancel the validation.</param>
    /// <returns>The payload when the message is valid; otherwise every error found.</returns>
    public async Task<Result<T>> ValidateAsync<T>(
        MessageEnvelope envelope,
        MessageContract<T> contract,
        IValidator<T>? payloadValidator,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(contract);
        Result envelopeResult = ValidateEnvelope(envelope, contract);
        if (envelopeResult.IsFailure)
        {
            return Result<T>.Failure(envelopeResult.Errors);
        }

        Result<T> payload = Deserialize(envelope.Body, contract);
        if (payload.IsFailure || payloadValidator is null)
        {
            return payload;
        }

        return await payloadValidator
            .ValidateToResultAsync(payload.Value, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool IsValidMessageId(string? messageId) =>
        !string.IsNullOrWhiteSpace(messageId)
        && messageId.Length <= MaxMessageIdLength
        && !TextRules.HasUnsafeCharacters(messageId);

    private static bool IsJson(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return false;
        }

        try
        {
            // application/json or a structured +json type such as application/cloudevents+json, in UTF-8 only.
            ContentType parsed = new(contentType);
            bool isJson = string.Equals(parsed.MediaType, MediaTypeNames.Application.Json, StringComparison.OrdinalIgnoreCase)
                || (parsed.MediaType.StartsWith("application/", StringComparison.OrdinalIgnoreCase)
                    && parsed.MediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
            bool isUtf8 = parsed.CharSet is null
                || string.Equals(parsed.CharSet, "utf-8", StringComparison.OrdinalIgnoreCase);
            return isJson && isUtf8;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static Result<T> Deserialize<T>(ReadOnlyMemory<byte> body, MessageContract<T> contract)
    {
        try
        {
            // A UTF-8 byte order mark is tolerated: some producers write it, and it carries no data.
            ReadOnlySpan<byte> json = body.Span.StartsWith(s_utf8ByteOrderMark) ? body.Span[s_utf8ByteOrderMark.Length..] : body.Span;
            T? payload = JsonSerializer.Deserialize<T>(json, contract.SerializerOptions);
            return payload is null ? MessageErrors.Malformed(null) : Result<T>.Success(payload);
        }
        catch (JsonException exception)
        {
            // Only the path is kept: the exception message can contain fragments of the rejected content.
            string? path = exception.Path is { Length: > 2 } jsonPath && jsonPath.StartsWith("$.", StringComparison.Ordinal)
                ? jsonPath[2..]
                : null;
            return MessageErrors.Malformed(path);
        }
        catch (NotSupportedException)
        {
            // System.Text.Json throws it, not JsonException, when a polymorphic payload has no type discriminator or
            // the discriminator is not the first property.
            return MessageErrors.Malformed(null);
        }
    }

    private Result ValidateEnvelope<T>(MessageEnvelope envelope, MessageContract<T> contract)
    {
        List<Error> errors = [];
        if (!IsValidMessageId(envelope.MessageId))
        {
            errors.Add(MessageErrors.InvalidMessageId);
        }

        if (!string.Equals(envelope.MessageType, contract.MessageType, StringComparison.Ordinal))
        {
            errors.Add(MessageErrors.UnexpectedType);
        }

        if (envelope.SchemaVersion is not int version || !contract.SupportedVersions.Contains(version))
        {
            errors.Add(MessageErrors.UnsupportedVersion);
        }

        if (!IsJson(envelope.ContentType))
        {
            errors.Add(MessageErrors.UnsupportedContentType);
        }

        if (envelope.Body.IsEmpty || envelope.Body.Length > contract.MaxBodyBytes)
        {
            errors.Add(MessageErrors.InvalidBodySize);
        }

        Error? timeError = ValidateSentAt(envelope.SentAt, contract);
        if (timeError is not null)
        {
            errors.Add(timeError);
        }

        return errors.Count == 0 ? Result.Success() : Result.Failure(errors);
    }

    private Error? ValidateSentAt<T>(DateTimeOffset? sentAt, MessageContract<T> contract)
    {
        if (sentAt is not DateTimeOffset sent)
        {
            return contract.RequireSentAt ? MessageErrors.MissingSentAt : null;
        }

        // Differences instead of now + skew or now - age: no overflow for any configured value.
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (sent - now > contract.MaxClockSkew)
        {
            return MessageErrors.SentInFuture;
        }

        if (contract.MaxAge is TimeSpan maxAge && now - sent > maxAge)
        {
            return MessageErrors.Expired;
        }

        return null;
    }
}
