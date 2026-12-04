using System.Security.Cryptography;
using StackExchange.Redis;

namespace MyApp.Redis.Locking;

/// <summary>
/// Acquires exclusive, expiring locks on resources in a single Redis-compatible server (the single-instance algorithm of
/// the Redis documentation: <c>SET key token NX PX ttl</c>, release and extension only by the owner's token).
/// </summary>
/// <remarks>
/// <para>
/// Use it to avoid duplicate work across instances (efficiency). When a duplicate write would corrupt data
/// (correctness), the lock alone is not enough: also check <see cref="DistributedLockHandle.FencingToken"/> or a database
/// constraint in the write, because a lock can be lost without the holder noticing in time.
/// </para>
/// <para>
/// The lock and the fencing counter are set by one script, so a holder can never get a higher token than a later
/// holder. The lease is renewed every third of its duration while the handle is alive; the handle's
/// <see cref="DistributedLockHandle.LostToken"/> is canceled when a renewal fails or cannot be confirmed in time.
/// </para>
/// </remarks>
/// <param name="connection">The shared connection to the server.</param>
/// <param name="keyspace">The key builder of the application.</param>
/// <param name="timeProvider">The clock used for waiting and renewing.</param>
/// <param name="logger">The logger.</param>
public sealed partial class RedisDistributedLock(
    IConnectionMultiplexer connection,
    RedisKeyspace keyspace,
    TimeProvider timeProvider,
    ILogger<RedisDistributedLock> logger)
{
    private const string AcquireScript = """
        if redis.call('SET', KEYS[1], ARGV[1], 'NX', 'PX', ARGV[2]) then
          return redis.call('INCR', KEYS[2])
        end
        return 0
        """;

    private static readonly TimeSpan s_minimumLease = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_firstRetryDelay = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan s_maximumRetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Tries to acquire the lock of a resource, waiting up to <paramref name="waitTime"/> while another owner holds it.
    /// </summary>
    /// <param name="resourceType">The type of the resource, for example <c>report</c>.</param>
    /// <param name="resourceId">The identifier of the resource.</param>
    /// <param name="leaseTime">How long the lock lives without renewal; at least one second.</param>
    /// <param name="waitTime">How long to wait for the lock; <see cref="TimeSpan.Zero"/> tries once.</param>
    /// <param name="cancellationToken">A token to cancel the wait.</param>
    /// <returns>The handle of the lock, or <see langword="null"/> when another owner kept it for the whole wait.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The lease is shorter than one second or the wait is negative.</exception>
    public async Task<DistributedLockHandle?> TryAcquireAsync(
        string resourceType,
        string resourceId,
        TimeSpan leaseTime,
        TimeSpan waitTime,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(leaseTime, s_minimumLease);
        ArgumentOutOfRangeException.ThrowIfLessThan(waitTime, TimeSpan.Zero);
        string key = keyspace.Lock(resourceType, resourceId);
        string fenceKey = keyspace.Fence(resourceType, resourceId);
        string ownerToken = Guid.NewGuid().ToString("N");
        IDatabase database = connection.GetDatabase();
        long start = timeProvider.GetTimestamp();
        TimeSpan delay = s_firstRetryDelay;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long fencingToken = await TakeAsync(database, key, fenceKey, ownerToken, leaseTime).ConfigureAwait(false);
            if (fencingToken > 0)
            {
                CancellationTokenSource lost = new(ValidFor(leaseTime), timeProvider);
                return new DistributedLockHandle(
                    database,
                    key,
                    ownerToken,
                    fencingToken,
                    lost,
                    (handle, token) => RenewAsync(database, handle, leaseTime, token));
            }

            TimeSpan remaining = waitTime - timeProvider.GetElapsedTime(start);
            if (remaining <= TimeSpan.Zero)
            {
                return null;
            }

            // Exponential backoff with jitter, never beyond the remaining wait.
            double factor = RandomNumberGenerator.GetInt32(500, 1500) / 1000.0;
            TimeSpan jittered = TimeSpan.FromMilliseconds(delay.TotalMilliseconds * factor);
            await Task.Delay(jittered < remaining ? jittered : remaining, timeProvider, cancellationToken).ConfigureAwait(false);
            delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, s_maximumRetryDelay.TotalMilliseconds));
        }
    }

    // The lock counts as held for 90% of the lease from the last confirmation, leaving room for clock and network delays.
    private static TimeSpan ValidFor(TimeSpan leaseTime) => leaseTime * 0.9;

    private static async Task<long> TakeAsync(IDatabase database, string key, string fenceKey, string ownerToken, TimeSpan leaseTime)
    {
        try
        {
            RedisResult result = await database.ScriptEvaluateAsync(
                AcquireScript,
                [key, fenceKey],
                [ownerToken, (long)leaseTime.TotalMilliseconds]).ConfigureAwait(false);
            return (long)result;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // The script may have run before the failure: release the lock if it is ours, then report the failure.
            try
            {
                await database.LockReleaseAsync(key, ownerToken).ConfigureAwait(false);
            }
            catch (Exception releaseException) when (releaseException is RedisException or TimeoutException)
            {
                // The lease expires by itself.
            }

            throw;
        }
    }

    private async Task RenewAsync(IDatabase database, DistributedLockHandle handle, TimeSpan leaseTime, CancellationToken cancellationToken)
    {
        TimeSpan interval = leaseTime / 3;
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(interval, timeProvider, cancellationToken).ConfigureAwait(false);
            bool extended;
            try
            {
                extended = await database.LockExtendAsync(handle.Key, handle.OwnerToken, leaseTime).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is RedisException or TimeoutException)
            {
                LogRenewalFailed(logger, exception, handle.Key);
                extended = false;
            }

            if (!extended)
            {
                LogLockLost(logger, handle.Key, handle.FencingToken);
                handle.MarkLost();
                return;
            }

            handle.ExtendDeadline(ValidFor(leaseTime));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Renewal of lock {Key} failed.")]
    private static partial void LogRenewalFailed(ILogger logger, Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lock {Key} with fencing token {FencingToken} was lost.")]
    private static partial void LogLockLost(ILogger logger, string key, long fencingToken);
}
