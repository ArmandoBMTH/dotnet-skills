using StackExchange.Redis;

namespace MyApp.Redis.Locking;

/// <summary>
/// Represents a distributed lock held by this process on a resource.
/// </summary>
/// <remarks>
/// <para>
/// A Redis lock is a lease: it can be lost while the work runs (a long pause, a network partition, a failover to a replica
/// that had not received the key). Observe <see cref="LostToken"/> in the work and protect the writes with
/// <see cref="FencingToken"/> (or a database constraint) when a second writer would corrupt data.
/// </para>
/// <para>
/// <see cref="LostToken"/> is canceled when a renewal fails, when another owner holds the key, when the server cannot
/// confirm a renewal before 90% of the lease has elapsed (even if Redis is unreachable), and when the handle is disposed.
/// Disposing stops the renewal and releases the lock only if this owner still holds it; it never throws for server
/// failures, because the key expires by itself.
/// </para>
/// </remarks>
public sealed class DistributedLockHandle : IAsyncDisposable
{
    private readonly IDatabase _database;
    private readonly CancellationTokenSource _lost;
    private readonly Task _renewal;
    private int _disposed;

    internal DistributedLockHandle(
        IDatabase database,
        string key,
        string ownerToken,
        long fencingToken,
        CancellationTokenSource lost,
        Func<DistributedLockHandle, CancellationToken, Task> renewal)
    {
        _database = database;
        Key = key;
        OwnerToken = ownerToken;
        FencingToken = fencingToken;
        _lost = lost;
        LostToken = lost.Token;
        _renewal = renewal(this, LostToken);
    }

    /// <summary>
    /// Gets the Redis key of the lock.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets the random value that identifies this owner; only it can extend or release the lock.
    /// </summary>
    public string OwnerToken { get; }

    /// <summary>
    /// Gets a number that increases every time the lock of the resource is acquired, set atomically with the lock. Store it
    /// with the data the lock protects and reject writes that carry a lower number.
    /// </summary>
    public long FencingToken { get; }

    /// <summary>
    /// Gets a token that is canceled when the lock is lost or may have been lost, or when the handle is disposed.
    /// </summary>
    public CancellationToken LostToken { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        bool wasLost = _lost.IsCancellationRequested;
        MarkLost();
        try
        {
            await _renewal.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The renewal loop ends by cancellation.
        }

        try
        {
            if (!wasLost)
            {
                // Releases only if the value is still this owner's token.
                await _database.LockReleaseAsync(Key, OwnerToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // The key expires by itself; a failed release only delays the next owner until then.
        }
        finally
        {
            _lost.Dispose();
        }
    }

    /// <summary>
    /// Pushes the local deadline after a confirmed renewal.
    /// </summary>
    /// <param name="validFor">How long the lock is considered held from now.</param>
    internal void ExtendDeadline(TimeSpan validFor)
    {
        try
        {
            _lost.CancelAfter(validFor);
        }
        catch (ObjectDisposedException)
        {
            // The handle was disposed while the renewal completed.
        }
    }

    internal void MarkLost()
    {
        try
        {
            _lost.Cancel();
        }
        catch (AggregateException)
        {
            // A callback registered by the caller on LostToken threw; the token is canceled anyway.
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }
    }
}
