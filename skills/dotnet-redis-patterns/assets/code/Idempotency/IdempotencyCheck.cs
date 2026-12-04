namespace MyApp.Redis.Idempotency;

/// <summary>
/// The result of starting an operation under an idempotency key.
/// </summary>
/// <param name="Status">What the caller must do.</param>
/// <param name="AttemptToken">
/// For <see cref="IdempotencyStatus.Started"/>, the token of this attempt; pass it to complete or abandon the record, so a
/// late attempt can never change the record of a newer one. <see langword="null"/> otherwise.
/// </param>
/// <param name="StoredResponse">The response stored when the operation completed; <see langword="null"/> otherwise.</param>
public sealed record IdempotencyCheck(IdempotencyStatus Status, string? AttemptToken, string? StoredResponse);
