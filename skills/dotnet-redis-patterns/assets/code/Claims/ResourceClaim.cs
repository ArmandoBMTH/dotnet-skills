namespace MyApp.Redis.Claims;

/// <summary>
/// Represents a user's temporary, exclusive claim on a resource, for example "this user is editing order 42".
/// </summary>
/// <param name="ResourceType">The type of the resource.</param>
/// <param name="ResourceId">The identifier of the resource.</param>
/// <param name="OwnerId">The opaque identifier of the user or process that holds the claim.</param>
/// <param name="ExpiresAt">When the claim expires unless it is renewed.</param>
public sealed record ResourceClaim(string ResourceType, string ResourceId, string OwnerId, DateTimeOffset ExpiresAt);
