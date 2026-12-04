namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;

/// <summary>
/// Remembers idempotency keys across instances. The Valkey implementation is <c>RedisIdempotencyStore</c> of the
/// <c>dotnet-redis-patterns</c> skill, adapted in <c>BuildingBlocks.Infrastructure/Caching/Valkey</c>.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Starts an operation under a key, unless it is running or completed.
    /// </summary>
    /// <param name="scope">The operation, for example the command name.</param>
    /// <param name="idempotencyKey">The key from the client or the message identifier.</param>
    /// <param name="fingerprint">A hash of the request, to detect a key reused with other content.</param>
    /// <param name="processingTimeout">How long the key stays in progress if the instance dies.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>What to do next.</returns>
    Task<IdempotencyCheck> BeginAsync(string scope, string idempotencyKey, string fingerprint, TimeSpan processingTimeout, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the response of a completed operation for later duplicates.
    /// </summary>
    /// <param name="scope">The operation.</param>
    /// <param name="idempotencyKey">The key.</param>
    /// <param name="fingerprint">The fingerprint used to begin.</param>
    /// <param name="attemptToken">The token returned by <see cref="BeginAsync"/>.</param>
    /// <param name="response">The serialized response.</param>
    /// <param name="retention">How long duplicates are recognized.</param>
    /// <returns><see langword="false"/> when the in-progress record expired before completion.</returns>
    Task<bool> CompleteAsync(string scope, string idempotencyKey, string fingerprint, string attemptToken, string response, TimeSpan retention);

    /// <summary>
    /// Releases the key after a failure, so a retry can run the operation.
    /// </summary>
    /// <param name="scope">The operation.</param>
    /// <param name="idempotencyKey">The key.</param>
    /// <param name="fingerprint">The fingerprint used to begin.</param>
    /// <param name="attemptToken">The token returned by <see cref="BeginAsync"/>.</param>
    /// <returns><see langword="true"/> when the record was removed.</returns>
    Task<bool> AbandonAsync(string scope, string idempotencyKey, string fingerprint, string attemptToken);
}
