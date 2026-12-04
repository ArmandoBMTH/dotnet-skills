using MyApp.Results;
using StackExchange.Redis;

namespace MyApp.Redis.Claims;

/// <summary>
/// Gives users temporary, exclusive claims on resources ("checked out for editing") stored in Redis, with atomic claim,
/// renewal and release by the owner.
/// </summary>
/// <remarks>
/// <para>
/// A claim is advisory coordination for people: it tells the second user who is working and until when. It does not
/// protect the data by itself; the database update still checks a concurrency token (row version) so that a write after
/// an expired claim cannot overwrite newer data.
/// </para>
/// <para>
/// Claiming again with the same owner renews the claim (re-entrant). Every operation is a single Lua script, so the check
/// and the change cannot interleave with another instance.
/// </para>
/// <para>
/// <see cref="ReleaseAsync"/> and <see cref="ForceReleaseAsync"/> take no cancellation token on purpose: a release must
/// still run when the request that triggers it is being canceled, or the claim stays until it expires.
/// </para>
/// </remarks>
/// <param name="connection">The shared connection to the server.</param>
/// <param name="keyspace">The key builder of the application.</param>
/// <param name="timeProvider">The clock used to compute expiry times.</param>
public sealed class RedisResourceClaims(IConnectionMultiplexer connection, RedisKeyspace keyspace, TimeProvider timeProvider)
{
    private const string ClaimScript = """
        local current = redis.call('GET', KEYS[1])
        if (not current) or current == ARGV[1] then
          redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
          return {1, ARGV[1], tonumber(ARGV[2])}
        end
        return {0, current, redis.call('PTTL', KEYS[1])}
        """;

    private const string RenewScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
          redis.call('PEXPIRE', KEYS[1], ARGV[2])
          return 1
        end
        return 0
        """;

    private const string ReleaseScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
          return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    private static readonly TimeSpan s_minimumDuration = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Claims a resource for an owner, or renews the claim when the owner already holds it.
    /// </summary>
    /// <param name="resourceType">The type of the resource, for example <c>order</c>.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <param name="ownerId">The opaque identifier of the user or process.</param>
    /// <param name="duration">How long the claim lives without renewal; at least one second.</param>
    /// <param name="cancellationToken">Checked before the command is sent; a command already sent cannot be canceled.</param>
    /// <returns>The claim, or <see cref="ClaimErrors.HeldByAnother"/> with the current holder and expiry.</returns>
    public async Task<Result<ResourceClaim>> ClaimAsync(
        string resourceType,
        string resourceId,
        string ownerId,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, s_minimumDuration);
        string key = KeyOf(resourceType, resourceId, ownerId);
        RedisResult[] outcome = (RedisResult[])(await connection.GetDatabase()
            .ScriptEvaluateAsync(ClaimScript, [key], [ownerId, (long)duration.TotalMilliseconds])
            .ConfigureAwait(false))!;
        string holderId = (string)outcome[1]!;
        DateTimeOffset expiresAt = ExpiresAt((long)outcome[2]);
        return (long)outcome[0] == 1
            ? new ResourceClaim(resourceType, resourceId, holderId, expiresAt)
            : ClaimErrors.HeldByAnother(holderId, expiresAt);
    }

    /// <summary>
    /// Extends a claim that the owner still holds.
    /// </summary>
    /// <param name="resourceType">The type of the resource.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <param name="ownerId">The opaque identifier of the owner.</param>
    /// <param name="duration">The new duration from now; at least one second.</param>
    /// <param name="cancellationToken">Checked before the command is sent; a command already sent cannot be canceled.</param>
    /// <returns>The renewed claim, or <see cref="ClaimErrors.NotHeld"/> when it expired or belongs to someone else.</returns>
    public async Task<Result<ResourceClaim>> RenewAsync(
        string resourceType,
        string resourceId,
        string ownerId,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, s_minimumDuration);
        string key = KeyOf(resourceType, resourceId, ownerId);
        RedisResult renewed = await connection.GetDatabase()
            .ScriptEvaluateAsync(RenewScript, [key], [ownerId, (long)duration.TotalMilliseconds])
            .ConfigureAwait(false);
        return (long)renewed == 1
            ? new ResourceClaim(resourceType, resourceId, ownerId, timeProvider.GetUtcNow().Add(duration))
            : ClaimErrors.NotHeld;
    }

    /// <summary>
    /// Releases a claim that the owner still holds.
    /// </summary>
    /// <param name="resourceType">The type of the resource.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <param name="ownerId">The opaque identifier of the owner.</param>
    /// <returns>A success, or <see cref="ClaimErrors.NotHeld"/> when the claim expired or belongs to someone else.</returns>
    public async Task<Result> ReleaseAsync(string resourceType, string resourceId, string ownerId)
    {
        string key = KeyOf(resourceType, resourceId, ownerId);
        RedisResult released = await connection.GetDatabase()
            .ScriptEvaluateAsync(ReleaseScript, [key], [ownerId])
            .ConfigureAwait(false);
        return (long)released == 1 ? Result.Success() : ClaimErrors.NotHeld;
    }

    /// <summary>
    /// Gets the current claim on a resource, if any.
    /// </summary>
    /// <param name="resourceType">The type of the resource.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <param name="cancellationToken">Checked before the command is sent; a command already sent cannot be canceled.</param>
    /// <returns>The current claim, or <see langword="null"/> when nobody holds it.</returns>
    public async Task<ResourceClaim?> GetAsync(string resourceType, string resourceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string key = keyspace.Claim(resourceType, resourceId);
        IDatabase database = connection.GetDatabase();
        RedisValueWithExpiry current = await database.StringGetWithExpiryAsync(key).ConfigureAwait(false);
        if (!current.Value.HasValue)
        {
            return null;
        }

        DateTimeOffset expiresAt = current.Expiry is TimeSpan remaining ? timeProvider.GetUtcNow().Add(remaining) : DateTimeOffset.MaxValue;
        return new ResourceClaim(resourceType, resourceId, current.Value.ToString(), expiresAt);
    }

    /// <summary>
    /// Removes a claim whoever holds it. Reserve it for administrators and audit every use.
    /// </summary>
    /// <param name="resourceType">The type of the resource.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <returns><see langword="true"/> when a claim was removed.</returns>
    public Task<bool> ForceReleaseAsync(string resourceType, string resourceId) =>
        // Removal without the owner check is the purpose of this method (audit-redis: ignore RD003).
        connection.GetDatabase().KeyDeleteAsync(keyspace.Claim(resourceType, resourceId));

    // PTTL is -1 for a key without expiry, which only a foreign write can create: report it as held indefinitely.
    private DateTimeOffset ExpiresAt(long remainingMilliseconds) =>
        remainingMilliseconds < 0 ? DateTimeOffset.MaxValue : timeProvider.GetUtcNow().AddMilliseconds(remainingMilliseconds);

    private string KeyOf(string resourceType, string resourceId, string ownerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        if (ownerId.Length > 128 || ownerId.AsSpan().ContainsAny('\r', '\n', '\0'))
        {
            throw new ArgumentException("The owner identifier must be an opaque identifier of up to 128 characters.", nameof(ownerId));
        }

        return keyspace.Claim(resourceType, resourceId);
    }
}
