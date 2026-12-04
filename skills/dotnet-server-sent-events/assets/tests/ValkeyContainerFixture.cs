using StackExchange.Redis;
using Testcontainers.Redis;

namespace MyApp.ServerSentEvents.Tests;

/// <summary>
/// Runs a Valkey server (BSD-3-Clause) in a Docker container for the backplane tests, through Testcontainers (MIT).
/// </summary>
public sealed class ValkeyContainerFixture : IAsyncLifetime
{
    /// <summary>
    /// The official Valkey image; pin the exact version the services run in production.
    /// </summary>
    public const string Image = "valkey/valkey:9.2.1";

    private readonly RedisContainer _container = new RedisBuilder(Image).Build();

    public IConnectionMultiplexer Connection { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Connection = await ConnectionMultiplexer.ConnectAsync($"{_container.GetConnectionString()},abortConnect=false");
    }

    public async ValueTask DisposeAsync()
    {
        await Connection.DisposeAsync();
        await _container.DisposeAsync();
    }
}
