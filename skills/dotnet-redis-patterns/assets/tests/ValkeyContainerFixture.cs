using System.Net;
using System.Net.Sockets;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace MyApp.Redis.Tests;

/// <summary>
/// Runs a Valkey server (BSD-3-Clause) in a Docker container for the tests, through Testcontainers (MIT).
/// </summary>
public sealed class ValkeyContainerFixture : IAsyncLifetime
{
    /// <summary>
    /// The official Valkey image used by the tests; pin the exact version the services run in production.
    /// </summary>
    public const string Image = "valkey/valkey:9.2.1";

    private readonly RedisContainer _container = new RedisBuilder(Image).Build();

    public string Configuration { get; private set; } = string.Empty;

    public IConnectionMultiplexer Connection { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Configuration = $"{_container.GetConnectionString()},abortConnect=false";
        Connection = await ConnectionMultiplexer.ConnectAsync(Configuration);
    }

    public async ValueTask DisposeAsync()
    {
        await Connection.DisposeAsync();
        await _container.DisposeAsync();
    }

    /// <summary>
    /// Starts a separate Valkey container that a test can stop, to simulate an unreachable server.
    /// </summary>
    /// <returns>The started container; the caller stops and disposes it.</returns>
    public static async Task<RedisContainer> StartDisposableContainerAsync()
    {
        RedisContainer container = new RedisBuilder(Image).Build();
        await container.StartAsync();
        return container;
    }

    /// <summary>
    /// Returns a free local port, to point a client at a server that does not exist.
    /// </summary>
    /// <returns>A port with nothing listening.</returns>
    public static int FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
