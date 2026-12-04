using System.Buffers;

namespace MyApp.Redis;

/// <summary>
/// Builds Redis keys under one application prefix, from segments that cannot contain the separator or be controlled by
/// the client.
/// </summary>
/// <remarks>
/// Keys follow the colon-separated convention: <c>{prefix}:{area}:{segment}...</c>, for example
/// <c>orders-api:lock:report:42</c>. Every instance of the application must use the same prefix; different applications or
/// environments sharing a server must use different prefixes. Segments accept only <c>[A-Za-z0-9._-]</c>: validate user
/// input at the boundary and pass identifiers, never free text.
/// </remarks>
public sealed class RedisKeyspace
{
    private const char Separator = ':';
    private const int MaxSegmentLength = 128;

    private static readonly SearchValues<char> s_segmentCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-");

    /// <summary>
    /// Initializes a new instance of the <see cref="RedisKeyspace"/> class.
    /// </summary>
    /// <param name="prefix">The prefix of the application, for example <c>orders-api</c> or <c>orders-api-staging</c>.</param>
    /// <exception cref="ArgumentException">The prefix is empty or contains characters that are not allowed.</exception>
    public RedisKeyspace(string prefix)
    {
        ValidateSegment(prefix, nameof(prefix));
        Prefix = prefix;
    }

    /// <summary>
    /// Gets the prefix of every key of the application.
    /// </summary>
    public string Prefix { get; }

    /// <summary>
    /// Builds the key of a distributed lock on a resource.
    /// </summary>
    /// <param name="resourceType">The type of the resource, for example <c>report</c>.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <remarks>
    /// The resource part is a hash tag (<c>{report:42}</c>), so the lock and its fencing counter live in the same cluster
    /// slot and one script can update both.
    /// </remarks>
    /// <returns>The key, for example <c>orders-api:lock:{report:42}</c>.</returns>
    public string Lock(string resourceType, string resourceId) => HashTagged("lock", resourceType, resourceId);

    /// <summary>
    /// Builds the key of the fencing counter of a resource.
    /// </summary>
    /// <param name="resourceType">The type of the resource.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <returns>The key, for example <c>orders-api:fence:{report:42}</c>.</returns>
    public string Fence(string resourceType, string resourceId) => HashTagged("fence", resourceType, resourceId);

    /// <summary>
    /// Builds the key of a user claim on a resource.
    /// </summary>
    /// <param name="resourceType">The type of the resource.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <returns>The key, for example <c>orders-api:claim:order:42</c>.</returns>
    public string Claim(string resourceType, string resourceId) => Build("claim", resourceType, resourceId);

    /// <summary>
    /// Builds the key of an idempotency record.
    /// </summary>
    /// <param name="scope">The operation or client the key belongs to, for example <c>create-payment</c>.</param>
    /// <param name="idempotencyKey">The idempotency key sent by the client or derived from the message identifier.</param>
    /// <returns>The key, for example <c>orders-api:idempotency:create-payment:9f2c...</c>.</returns>
    public string Idempotency(string scope, string idempotencyKey) => Build("idempotency", scope, idempotencyKey);

    /// <summary>
    /// Builds a key from validated segments under the application prefix.
    /// </summary>
    /// <param name="segments">The segments after the prefix.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">A segment is empty, too long or contains characters that are not allowed.</exception>
    public string Build(params ReadOnlySpan<string> segments)
    {
        if (segments.IsEmpty)
        {
            throw new ArgumentException("At least one segment is required.", nameof(segments));
        }

        foreach (string segment in segments)
        {
            ValidateSegment(segment, nameof(segments));
        }

        return string.Join(Separator, [Prefix, .. segments]);
    }

    private string HashTagged(string area, string resourceType, string resourceId)
    {
        ValidateSegment(resourceType, nameof(resourceType));
        ValidateSegment(resourceId, nameof(resourceId));
        return $"{Build(area)}{Separator}{{{resourceType}{Separator}{resourceId}}}";
    }

    private static void ValidateSegment(string segment, string parameterName)
    {
        if (string.IsNullOrEmpty(segment) || segment.Length > MaxSegmentLength || segment.AsSpan().ContainsAnyExcept(s_segmentCharacters))
        {
            throw new ArgumentException("A key segment must be 1 to 128 characters of [A-Za-z0-9._-].", parameterName);
        }
    }
}
