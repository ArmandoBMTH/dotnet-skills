using System.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MyApp.Redis.Caching;
using StackExchange.Redis;

namespace MyApp.Redis.Tests;

public sealed class HybridCacheInvalidationBusTests(ValkeyContainerFixture valkey) : IClassFixture<ValkeyContainerFixture>
{
    // A prefix per test (xUnit creates one instance per test): each test has its own keys and invalidation channel.
    private readonly string _prefix = $"tests-{Guid.NewGuid():N}";
    private string _database = "v1";

    [Fact]
    public async Task RemoveAsync_InOneInstance_DoesNotClearTheMemoryOfAnother()
    {
        string key = $"order:{Guid.NewGuid():N}";
        await using ServiceProvider instanceA = CreateInstance();
        await using ServiceProvider instanceB = CreateInstance();
        HybridCache cacheB = instanceB.GetRequiredService<HybridCache>();
        await cacheB.GetOrCreateAsync(key, LoadAsync, cancellationToken: TestContext.Current.CancellationToken);

        _database = "v2";
        await instanceA.GetRequiredService<HybridCache>().RemoveAsync(key, TestContext.Current.CancellationToken);
        string seenByB = await cacheB.GetOrCreateAsync(key, LoadAsync, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("v1", seenByB);
    }

    [Fact]
    public async Task InvalidateKeyAsync_InOneInstance_ClearsTheMemoryOfAnother()
    {
        string key = $"order:{Guid.NewGuid():N}";
        await using ServiceProvider instanceA = CreateInstance();
        await using ServiceProvider instanceB = CreateInstance();
        await StartBusAsync(instanceA);
        await StartBusAsync(instanceB);

        // The subscription starts in the background: wait until both instances listen.
        await WaitForSubscribersAsync(2);
        HybridCache cacheB = instanceB.GetRequiredService<HybridCache>();
        await cacheB.GetOrCreateAsync(key, LoadAsync, cancellationToken: TestContext.Current.CancellationToken);

        _database = "v2";
        await instanceA.GetRequiredService<HybridCacheInvalidationBus>().InvalidateKeyAsync(key, TestContext.Current.CancellationToken);
        string seenByB = await ReadUntilAsync(cacheB, key, "v2", tags: null);

        Assert.Equal("v2", seenByB);
    }

    [Fact]
    public async Task InvalidateTagAsync_InOneInstance_ClearsTaggedEntriesInAnother()
    {
        string key = $"order:{Guid.NewGuid():N}";
        string tag = $"orders-{Guid.NewGuid():N}";
        await using ServiceProvider instanceA = CreateInstance();
        await using ServiceProvider instanceB = CreateInstance();
        await StartBusAsync(instanceA);
        await StartBusAsync(instanceB);

        // The subscription starts in the background: wait until both instances listen.
        await WaitForSubscribersAsync(2);
        HybridCache cacheB = instanceB.GetRequiredService<HybridCache>();
        await cacheB.GetOrCreateAsync(key, LoadAsync, tags: [tag], cancellationToken: TestContext.Current.CancellationToken);

        _database = "v3";
        await instanceA.GetRequiredService<HybridCacheInvalidationBus>().InvalidateTagAsync(tag, TestContext.Current.CancellationToken);
        string seenByB = await ReadUntilAsync(cacheB, key, "v3", tags: [tag]);

        Assert.Equal("v3", seenByB);
    }

    [Fact]
    public async Task RemoveByTagAsync_InOneInstance_DoesNotStopAnotherFromReadingOldTaggedEntries()
    {
        string key = $"order:{Guid.NewGuid():N}";
        string tag = $"orders-{Guid.NewGuid():N}";
        await using ServiceProvider instanceA = CreateInstance();
        await using ServiceProvider instanceB = CreateInstance();
        HybridCache cacheB = instanceB.GetRequiredService<HybridCache>();
        await cacheB.GetOrCreateAsync(key, LoadAsync, tags: [tag], cancellationToken: TestContext.Current.CancellationToken);

        _database = "v2";
        await instanceA.GetRequiredService<HybridCache>().RemoveByTagAsync(tag, TestContext.Current.CancellationToken);
        string seenByB = await cacheB.GetOrCreateAsync(key, LoadAsync, tags: [tag], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("v1", seenByB);
    }

    [Fact]
    public async Task HandleMessage_WildcardTagFromAnotherClient_IsIgnored()
    {
        string key = $"order:{Guid.NewGuid():N}";
        string tag = $"orders-{Guid.NewGuid():N}";
        await using ServiceProvider instanceB = CreateInstance();
        await StartBusAsync(instanceB);
        HybridCache cacheB = instanceB.GetRequiredService<HybridCache>();
        await cacheB.GetOrCreateAsync(key, LoadAsync, tags: [tag], cancellationToken: TestContext.Current.CancellationToken);
        await WaitForSubscribersAsync(1);

        _database = "v2";
        RedisChannel channel = Channel();
        await valkey.Connection.GetSubscriber().PublishAsync(channel, $"{Guid.NewGuid():N}|t|*");
        await valkey.Connection.GetSubscriber().PublishAsync(channel, "not-an-instance|k|" + key);

        // Proving that nothing happens needs a wait: give the messages time to be delivered and handled.
        // audit-tests: ignore TS004 (a negative check needs a wait).
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        string seenByB = await cacheB.GetOrCreateAsync(key, LoadAsync, tags: [tag], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("v1", seenByB);
    }

    [Fact]
    public async Task StartAsync_ServerUnavailable_DoesNotBlockTheApplication()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddRedisPatterns($"127.0.0.1:{ValkeyContainerFixture.FreePort()},connectTimeout=200", "tests");
        await using ServiceProvider instance = services.BuildServiceProvider();
        long start = TimeProvider.System.GetTimestamp();

        await StartBusAsync(instance);

        Assert.True(TimeProvider.System.GetElapsedTime(start) < TimeSpan.FromSeconds(2));
        foreach (IHostedService hostedService in instance.GetServices<IHostedService>())
        {
            await hostedService.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    private static async Task StartBusAsync(ServiceProvider instance)
    {
        foreach (IHostedService hostedService in instance.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }
    }

    private ValueTask<string> LoadAsync(CancellationToken cancellationToken) => ValueTask.FromResult(_database);

    private ServiceProvider CreateInstance()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddRedisPatterns(valkey.Configuration, _prefix);
        return services.BuildServiceProvider();
    }

    private RedisChannel Channel() => RedisChannel.Literal(new RedisKeyspace(_prefix).Build("cache-invalidation"));

    // Pub/Sub has no subscription confirmation for other clients: poll the server instead of sleeping.
    private async Task WaitForSubscribersAsync(long expected)
    {
        IServer server = valkey.Connection.GetServer(valkey.Connection.GetEndPoints()[0]);
        long start = Stopwatch.GetTimestamp();
        while (await server.SubscriptionSubscriberCountAsync(Channel()) < expected)
        {
            Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(5), "The invalidation bus did not subscribe in time.");
            // audit-tests: ignore TS004 (polling interval).
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }

    // Invalidations arrive asynchronously: read until the expected value appears or 5 seconds pass.
    private async Task<string> ReadUntilAsync(HybridCache cache, string key, string expected, string[]? tags)
    {
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            string value = await cache.GetOrCreateAsync(key, LoadAsync, tags: tags, cancellationToken: TestContext.Current.CancellationToken);
            if (value == expected || Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(5))
            {
                return value;
            }

            // audit-tests: ignore TS004 (polling interval).
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }
}
