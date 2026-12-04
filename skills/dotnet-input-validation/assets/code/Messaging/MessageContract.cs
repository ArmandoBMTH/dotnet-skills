using System.Text.Json;

namespace MyApp.Validation.Messaging;

/// <summary>
/// Describes what a consumer accepts for one message type.
/// </summary>
/// <typeparam name="T">The type of the payload.</typeparam>
public sealed class MessageContract<T>
{
    /// <summary>
    /// Gets the logical message type the consumer accepts.
    /// </summary>
    public required string MessageType { get; init; }

    /// <summary>
    /// Gets the payload versions the consumer can process.
    /// </summary>
    public required IReadOnlySet<int> SupportedVersions { get; init; }

    /// <summary>
    /// Gets the serializer options of the payload. Defaults to <see cref="MessageSerialization.Strict"/>.
    /// </summary>
    public JsonSerializerOptions SerializerOptions { get; init; } = MessageSerialization.Strict;

    /// <summary>
    /// Gets the maximum size of the body in bytes. Defaults to 256 KiB.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxBodyBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 256 * 1024;

    /// <summary>
    /// Gets how far in the future the send time may be, to tolerate clock differences. Defaults to 5 minutes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan MaxClockSkew
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            field = value;
        }
    } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets the maximum age of a message; older messages are rejected. <see langword="null"/> accepts any age.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public TimeSpan? MaxAge
    {
        get;
        init
        {
            if (value is TimeSpan maxAge)
            {
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxAge, TimeSpan.Zero);
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the envelope must carry the send time. Defaults to <see langword="false"/>.
    /// </summary>
    public bool RequireSentAt { get; init; }
}
