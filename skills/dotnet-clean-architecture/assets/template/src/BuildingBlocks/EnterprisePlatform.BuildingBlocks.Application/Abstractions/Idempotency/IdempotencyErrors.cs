namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;

/// <summary>
/// The errors of idempotent commands, with the codes of the <c>dotnet-redis-patterns</c> skill.
/// </summary>
public static class IdempotencyErrors
{
    /// <summary>
    /// The key is missing or not 16 to 64 characters of <c>[A-Za-z0-9_-]</c> (400).
    /// </summary>
    public static readonly Error KeyRequired =
        Error.Validation("Idempotency.KeyRequired", "A valid Idempotency-Key header is required.", "Idempotency-Key");

    /// <summary>
    /// Another request with the same key is running (409).
    /// </summary>
    public static readonly Error InProgress =
        Error.Conflict("Idempotency.InProgress", "A request with this idempotency key is still being processed.");

    /// <summary>
    /// The key was used with a different request (422).
    /// </summary>
    public static readonly Error KeyReused =
        Error.Failure("Idempotency.KeyReused", "The idempotency key was already used with a different request.");
}
