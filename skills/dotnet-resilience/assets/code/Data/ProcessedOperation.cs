namespace MyApp.Resilience.Data;

/// <summary>
/// A record that one operation (an HTTP request with an idempotency key, a delivered message) was applied, written in
/// the same transaction as the operation's changes.
/// </summary>
/// <remarks>
/// Its primary key (<see cref="Scope"/>, <see cref="Key"/>) makes a second application fail, even when two deliveries
/// run at the same time, and lets a commit whose outcome is unknown be verified. Map it with
/// <see cref="ProcessedOperationModelBuilderExtensions.AddProcessedOperations"/>.
/// </remarks>
public sealed class ProcessedOperation
{
    /// <summary>
    /// The maximum length of <see cref="Scope"/>.
    /// </summary>
    public const int MaxScopeLength = 100;

    /// <summary>
    /// The maximum length of <see cref="Key"/>.
    /// </summary>
    public const int MaxKeyLength = 255;

    /// <summary>
    /// Gets the kind of operation, for example <c>create-order</c>, so keys of different operations never collide.
    /// </summary>
    public required string Scope { get; init; }

    /// <summary>
    /// Gets the operation's key: the client's idempotency key or the message identifier (visible ASCII).
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets when the operation was applied (UTC), used to purge old records.
    /// </summary>
    public required DateTimeOffset ProcessedAt { get; init; }
}
