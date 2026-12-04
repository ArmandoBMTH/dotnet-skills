using MyApp.Results;

namespace MyApp.Redis.Idempotency;

/// <summary>
/// Provides the errors of idempotent operations, with the status codes the IETF Idempotency-Key draft recommends once
/// translated by the Result pattern (400, 409 and 422).
/// </summary>
public static class IdempotencyErrors
{
    /// <summary>
    /// The error for a missing or malformed idempotency key (400).
    /// </summary>
    public static readonly Error KeyRequired =
        Error.Validation("Idempotency.KeyRequired", "A valid Idempotency-Key header is required.", "Idempotency-Key");

    /// <summary>
    /// The error for a request whose key is still being processed (409).
    /// </summary>
    public static readonly Error InProgress =
        Error.Conflict("Idempotency.InProgress", "A request with this idempotency key is still being processed.");

    /// <summary>
    /// The error for a key reused with a different request (422).
    /// </summary>
    public static readonly Error KeyReused =
        Error.Failure("Idempotency.KeyReused", "The idempotency key was already used with a different request.");
}
