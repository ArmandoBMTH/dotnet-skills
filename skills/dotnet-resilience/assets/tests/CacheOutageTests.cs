using System.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace MyApp.Resilience.Tests;

/// <summary>
/// <c>HybridCache</c> with a Valkey distributed level that is down: reads fall back to the data source, and the
/// connection's backlog policy decides whether every cache miss first waits for the command timeout.
/// </summary>
public sealed class CacheOutageTests
{
    [Fact]
    public async Task ServerDown_DefaultBacklog_EveryMissWaitsForTheCommandTimeout()
    {
        await using ServiceProvider services = Build(BacklogPolicy.Default);
        HybridCache cache = services.GetRequiredService<HybridCache>();
        await cache.GetOrCreateAsync("warm-up", static _ => ValueTask.FromResult(0), cancellationToken: TestContext.Current.CancellationToken);

        Stopwatch elapsed = Stopwatch.StartNew();
        string value = await cache.GetOrCreateAsync("product:1", static _ => ValueTask.FromResult("from database"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("from database", value);
        Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(900), $"Took {elapsed.Elapsed}.");
    }

    [Fact]
    public async Task ServerDown_FailFastBacklog_MissesGoStraightToTheDataSource()
    {
        await using ServiceProvider services = Build(BacklogPolicy.FailFast);
        HybridCache cache = services.GetRequiredService<HybridCache>();
        await cache.GetOrCreateAsync("warm-up", static _ => ValueTask.FromResult(0), cancellationToken: TestContext.Current.CancellationToken);

        Stopwatch elapsed = Stopwatch.StartNew();
        string value = await cache.GetOrCreateAsync("product:1", static _ => ValueTask.FromResult("from database"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("from database", value);
        Assert.True(elapsed.Elapsed < TimeSpan.FromMilliseconds(300), $"Took {elapsed.Elapsed}.");
    }

    private static ServiceProvider Build(BacklogPolicy backlog)
    {
        ConfigurationOptions options = ConfigurationOptions.Parse(
            $"127.0.0.1:{UnresponsiveServer.ClosedPort()},abortConnect=false,connectTimeout=500,asyncTimeout=1000,syncTimeout=1000");
        options.BacklogPolicy = backlog;

        ServiceCollection services = new();
        services.AddLogging();
        services.AddStackExchangeRedisCache(cache => cache.ConfigurationOptions = options);
        services.AddHybridCache();
        return services.BuildServiceProvider();
    }
}
