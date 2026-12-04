using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Hybrid;
using StackExchange.Redis;

namespace MyApp.Redis.Caching;

/// <summary>
/// Removes cache entries in every instance of the application: locally, in Redis, and in the in-memory level of the other
/// instances through Redis Pub/Sub.
/// </summary>
/// <remarks>
/// <para>
/// <c>HybridCache</c> in .NET 10 has no backplane. <c>RemoveAsync</c> in one instance clears Redis and that instance's
/// memory, but the other instances keep serving their in-memory copy until its <c>LocalCacheExpiration</c>.
/// <c>RemoveByTagAsync</c> is logical and per instance: another instance keeps accepting old entries of the tag, from its
/// memory and from Redis, until each entry's <c>Expiration</c> (verified). This bus broadcasts each invalidation so every
/// instance applies it.
/// </para>
/// <para>
/// Pub/Sub delivers at most once: an instance that is disconnected at that moment misses the message. Keep
/// <c>LocalCacheExpiration</c> short, keep <c>Expiration</c> short for tagged data, and call the bus only after the database
/// transaction committed. Messages are validated before they are applied, and the wildcard tag <c>*</c> is never accepted.
/// </para>
/// </remarks>
/// <param name="connection">The shared connection to the server.</param>
/// <param name="keyspace">The key builder of the application.</param>
/// <param name="cache">The cache of this instance.</param>
/// <param name="timeProvider">The clock used between subscription attempts.</param>
/// <param name="logger">The logger.</param>
public sealed partial class HybridCacheInvalidationBus(
    IConnectionMultiplexer connection,
    RedisKeyspace keyspace,
    HybridCache cache,
    TimeProvider timeProvider,
    ILogger<HybridCacheInvalidationBus> logger) : IHostedService, IDisposable
{
    private const string KeyMarker = "k|";
    private const string TagMarker = "t|";
    private const int InstanceIdLength = 32;
    private const int MaxValueLength = 1024;

    private static readonly SearchValues<char> s_hexCharacters = SearchValues.Create("0123456789abcdef");
    private static readonly TimeSpan s_maximumRetryDelay = TimeSpan.FromSeconds(30);

    private readonly string _instanceId = Guid.NewGuid().ToString("N");
    private readonly RedisChannel _channel = RedisChannel.Literal(keyspace.Build("cache-invalidation"));
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>
    /// Removes an entry in every instance.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="cancellationToken">A token to cancel the local removal.</param>
    /// <returns>A task that completes when the entry is removed locally and the message is published.</returns>
    public async Task InvalidateKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateValue(key, nameof(key));
        await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
        await PublishAsync(KeyMarker + key).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes every entry with a tag in every instance.
    /// </summary>
    /// <param name="tag">The tag; the wildcard <c>*</c> is not accepted.</param>
    /// <param name="cancellationToken">A token to cancel the local removal.</param>
    /// <returns>A task that completes when the tag is invalidated locally and the message is published.</returns>
    public async Task InvalidateTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        ValidateValue(tag, nameof(tag));
        if (tag == "*")
        {
            throw new ArgumentException("The wildcard tag invalidates the whole cache; it is not broadcast.", nameof(tag));
        }

        await cache.RemoveByTagAsync(tag, cancellationToken).ConfigureAwait(false);
        await PublishAsync(TagMarker + tag).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts subscribing in the background, so the application starts even while the server is unavailable.
    /// </summary>
    /// <param name="cancellationToken">Not used: the subscription retries until the bus stops.</param>
    /// <returns>A completed task.</returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = SubscribeWithRetryAsync(_stopping.Token);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await connection.GetSubscriber().UnsubscribeAsync(_channel).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // Nothing to clean up when the server is unreachable.
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _stopping.Dispose();

    private static void ValidateValue(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
        if (value.Length > MaxValueLength)
        {
            throw new ArgumentException($"The value must have up to {MaxValueLength} characters.", parameterName);
        }
    }

    private async Task SubscribeWithRetryAsync(CancellationToken stoppingToken)
    {
        TimeSpan delay = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // StackExchange.Redis restores the subscription after a reconnection; only the first one needs retries.
                await connection.GetSubscriber().SubscribeAsync(_channel, (channel, message) => OnMessage(message)).ConfigureAwait(false);
                return;
            }
            // audit-resilience: ignore RSL004 (retried until the host stops).
            catch (Exception exception) when (exception is RedisException or TimeoutException)
            {
                // Retried until the host stops (a pipeline would need unbounded attempts); jitter spreads the instances
                // that lost the server together.
                LogSubscriptionFailed(logger, exception, delay.TotalMilliseconds);
            }

            try
            {
                await Task.Delay(delay * (RandomNumberGenerator.GetInt32(500, 1001) / 1000.0), timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = delay * 2 < s_maximumRetryDelay ? delay * 2 : s_maximumRetryDelay;
        }
    }

    private Task<long> PublishAsync(string invalidation) =>
        connection.GetSubscriber().PublishAsync(_channel, $"{_instanceId}|{invalidation}");

    // Subscription callbacks run on the library's message dispatch: keep them short and run the removal, which awaits
    // Redis, on the thread pool.
    private void OnMessage(RedisValue message) => _ = Task.Run(() => HandleAsync(message));

    private async Task HandleAsync(RedisValue message)
    {
        // Format: {instance id: 32 lowercase hex}|{k or t}|{key or tag}. Anything else is ignored.
        string text = message.ToString();
        if (text.Length <= InstanceIdLength + 3
            || text.Length > InstanceIdLength + 3 + MaxValueLength
            || text[InstanceIdLength] != '|'
            || text.AsSpan(0, InstanceIdLength).ContainsAnyExcept(s_hexCharacters)
            || text.AsSpan(0, InstanceIdLength).SequenceEqual(_instanceId))
        {
            return;
        }

        string invalidation = text[(InstanceIdLength + 1)..];
        try
        {
            if (invalidation.StartsWith(KeyMarker, StringComparison.Ordinal))
            {
                await cache.RemoveAsync(invalidation[KeyMarker.Length..]).ConfigureAwait(false);
            }
            else if (invalidation.StartsWith(TagMarker, StringComparison.Ordinal) && invalidation[TagMarker.Length..] != "*")
            {
                await cache.RemoveByTagAsync(invalidation[TagMarker.Length..]).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // This is the boundary of a background callback: log and continue; the entry still expires.
            LogInvalidationFailed(logger, exception, invalidation);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cache invalidation {Invalidation} from another instance failed.")]
    private static partial void LogInvalidationFailed(ILogger logger, Exception exception, string invalidation);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Subscription to cache invalidations failed; retrying in {DelayMilliseconds} ms.")]
    private static partial void LogSubscriptionFailed(ILogger logger, Exception exception, double delayMilliseconds);
}
