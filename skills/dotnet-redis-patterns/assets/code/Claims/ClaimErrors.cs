using MyApp.Results;

namespace MyApp.Redis.Claims;

/// <summary>
/// Provides the errors of resource claims.
/// </summary>
public static class ClaimErrors
{
    /// <summary>
    /// The metadata key with the opaque identifier of the current holder.
    /// </summary>
    public const string HolderKey = "holderId";

    /// <summary>
    /// The metadata key with the time at which the current claim expires.
    /// </summary>
    public const string ExpiresAtKey = "expiresAt";

    /// <summary>
    /// The error for a resource claimed by another owner. The holder and expiry travel as metadata.
    /// </summary>
    /// <param name="holderId">The opaque identifier of the current holder.</param>
    /// <param name="expiresAt">When the current claim expires.</param>
    /// <returns>A conflict error.</returns>
    public static Error HeldByAnother(string holderId, DateTimeOffset expiresAt) =>
        Error.Conflict("Claim.HeldByAnother", "Another user is working on this resource.")
            .WithMetadata(HolderKey, holderId)
            .WithMetadata(ExpiresAtKey, expiresAt);

    /// <summary>
    /// The error for renewing or releasing a claim that this owner does not hold (it expired or was taken over).
    /// </summary>
    public static readonly Error NotHeld = Error.Conflict("Claim.NotHeld", "The claim on this resource is no longer yours.");
}
