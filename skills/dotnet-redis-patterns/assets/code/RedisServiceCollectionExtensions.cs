using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyApp.Redis.Caching;
using MyApp.Redis.Claims;
using MyApp.Redis.Idempotency;
using MyApp.Redis.Locking;
using StackExchange.Redis;

namespace MyApp.Redis;

/// <summary>
/// Registers one shared Redis connection for coordination, the two-level cache on its own connection and the
/// coordination services.
/// </summary>
public static class RedisServiceCollectionExtensions
{
    /// <summary>
    /// Registers a single <see cref="IConnectionMultiplexer"/>, <c>HybridCache</c> with Redis as the distributed level, the
    /// <see cref="HybridCacheInvalidationBus"/>, and <see cref="RedisDistributedLock"/>, <see cref="RedisResourceClaims"/> and
    /// <see cref="RedisIdempotencyStore"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The connection string comes from configuration or a secret store, never from code. <c>abortConnect</c> is forced to
    /// <see langword="false"/> so the application starts and reconnects while the server is unavailable; resolving the
    /// connection still waits up to <c>connectTimeout</c> for the first attempt. The cache's connection uses
    /// <see cref="BacklogPolicy.FailFast"/>, so a cache outage costs no wait per call; locks, claims and idempotency
    /// records keep the default backlog and fail closed.
    /// </para>
    /// <para>
    /// Cache data and coordination data belong on separate servers: the eviction policy is per server, and the one that
    /// suits a cache (<c>allkeys-lru</c>) evicts locks, claims and idempotency records. Pass the cache server in
    /// <paramref name="cacheConfiguration"/>; without it the cache uses the coordination server, which only suits
    /// development and tests.
    /// </para>
    /// <para>
    /// Cache entries default to 10 minutes in Redis and 30 seconds in memory, because other instances keep their memory copy
    /// until it expires; change them with <paramref name="configureCache"/>. Call this method once.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The StackExchange.Redis configuration string of the coordination server (<c>noeviction</c>): locks, claims,
    /// idempotency records and the invalidation channel. For example <c>coordination.example.com:6380,ssl=true</c>.
    /// </param>
    /// <param name="keyPrefix">The prefix of every key of the application, for example <c>orders-api</c>.</param>
    /// <param name="configureCache">An optional change to the <c>HybridCache</c> options after the defaults.</param>
    /// <param name="cacheConfiguration">
    /// The configuration string of the cache server (<c>allkeys-lru</c>), or <see langword="null"/> to use the coordination
    /// server (development and tests only).
    /// </param>
    /// <returns>The same service collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">The patterns are already registered.</exception>
    public static IServiceCollection AddRedisPatterns(
        this IServiceCollection services,
        string configuration,
        string keyPrefix,
        Action<HybridCacheOptions>? configureCache = null,
        string? cacheConfiguration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(configuration);
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(RedisKeyspace)))
        {
            throw new InvalidOperationException("AddRedisPatterns is already registered; call it once.");
        }

        RedisKeyspace keyspace = new(keyPrefix);
        ConfigurationOptions options = ConfigurationOptions.Parse(configuration);
        options.AbortOnConnectFail = false;

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
        services.AddSingleton(keyspace);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<RedisDistributedLock>();
        services.AddSingleton<RedisResourceClaims>();
        services.AddSingleton<RedisIdempotencyStore>();

        // The distributed cache gets its own connection from the same settings. Do not share the multiplexer through
        // RedisCacheOptions.ConnectionMultiplexerFactory: with it, consumers received different HybridCache instances and
        // missed each other's tag invalidations (verified with 10.0.15 and HybridCache 10.11.1).
        // While the server is unreachable, cache commands fail at once and HybridCache falls back to the data source;
        // with the default backlog every miss first waited for the command timeout (dotnet-resilience skill).
        ConfigurationOptions cacheConnection = cacheConfiguration is null ? options.Clone() : ConfigurationOptions.Parse(cacheConfiguration);
        cacheConnection.AbortOnConnectFail = false;
        cacheConnection.BacklogPolicy = BacklogPolicy.FailFast;
        services.AddStackExchangeRedisCache(cacheOptions =>
        {
            cacheOptions.ConfigurationOptions = cacheConnection;
            cacheOptions.InstanceName = $"{keyspace.Prefix}:cache:";
        });
        services.AddHybridCache(cacheOptions =>
        {
            cacheOptions.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(10),
                LocalCacheExpiration = TimeSpan.FromSeconds(30),
            };
            configureCache?.Invoke(cacheOptions);
        });
        services.AddSingleton<HybridCacheInvalidationBus>();
        services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<HybridCacheInvalidationBus>());
        return services;
    }
}
