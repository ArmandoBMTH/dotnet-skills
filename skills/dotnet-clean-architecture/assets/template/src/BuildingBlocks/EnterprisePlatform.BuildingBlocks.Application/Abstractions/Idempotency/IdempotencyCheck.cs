namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;

/// <summary>
/// The answer of <see cref="IIdempotencyStore.BeginAsync"/>.
/// </summary>
/// <param name="Status">What the caller must do.</param>
/// <param name="AttemptToken">The token of this attempt when it started.</param>
/// <param name="StoredResponse">The stored response when the operation already completed.</param>
public sealed record IdempotencyCheck(IdempotencyStatus Status, string? AttemptToken, string? StoredResponse);
