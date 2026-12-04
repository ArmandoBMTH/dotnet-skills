using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sample.Orders;
using Testcontainers.PostgreSql;

namespace MyApp.Resilience.Tests;

/// <summary>
/// PostgreSQL in a container for the sample's API tests (Testcontainers, Docker required): the order endpoints depend on
/// keys and constraints, which dotnet-testing tests only on the production engine. One server per test class, one
/// database per factory.
/// </summary>
public sealed class OrdersDatabaseServer : IAsyncLifetime
{
    /// <summary>
    /// The image, pinned to the production major version (the same as dotnet-testing).
    /// </summary>
    public const string Image = "postgres:18.7-alpine";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    /// <summary>
    /// Returns the connection string of a database no other factory uses; EF Core creates it.
    /// </summary>
    /// <returns>The connection string.</returns>
    public string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = $"orders_{Guid.NewGuid():N}" }.ConnectionString;

    /// <inheritdoc/>
    public ValueTask InitializeAsync() => new(_container.StartAsync(TestContext.Current.CancellationToken));

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

/// <summary>
/// Hosts the sample with a stub inventory service, a scripted notification sender and its own PostgreSQL database. The
/// resilience pipelines and the EF Core execution strategy are the real ones, with short timeouts.
/// </summary>
/// <param name="database">The PostgreSQL server of the test class.</param>
public sealed class OrdersAppFactory(OrdersDatabaseServer database) : WebApplicationFactory<Program>
{
    private readonly string _connectionString = database.NewDatabase();

    /// <summary>
    /// Gets or sets the inventory service's behavior for each attempt (1-based) and request.
    /// </summary>
    public Func<int, HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> InventoryBehavior { get; set; } =
        (_, _, _) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));

    /// <summary>
    /// Gets the stub inventory service.
    /// </summary>
    public StubHttpHandler Inventory { get; private set; } = null!;

    /// <summary>
    /// Gets the scripted notification sender.
    /// </summary>
    public ScriptedSender Sender { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Orders", _connectionString);
        builder.UseSetting("Database:Provider", "PostgreSql");
        builder.UseSetting("Dependencies:Inventory:BaseAddress", "http://inventory.test/");
        builder.UseSetting("Dependencies:Inventory:AttemptTimeout", "00:00:00.500");
        builder.UseSetting("Dependencies:Inventory:TotalTimeout", "00:00:03");
        builder.UseSetting("Dependencies:Inventory:ConnectTimeout", "00:00:00.200");
        builder.UseSetting("Dependencies:Inventory:RetryBaseDelay", "00:00:00.010");
        builder.UseSetting("Dependencies:Inventory:CircuitBreakerMinimumThroughput", "6");
        builder.UseSetting("Dependencies:Notifications:RetryBaseDelay", "00:00:00.010");

        builder.ConfigureTestServices(services =>
        {
            Inventory = new StubHttpHandler((attempt, request, token) => InventoryBehavior(attempt, request, token));
            services.AddHttpClient(nameof(IInventoryClient)).ConfigurePrimaryHttpMessageHandler(() => Inventory);

            services.RemoveAll<INotificationSender>();
            services.AddSingleton<INotificationSender>(Sender);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        IHost host = base.CreateHost(builder);

        // The sample has no migrations; a real project applies its migrations here instead.
        using IServiceScope scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>
    /// A notification sender that fails the first sends it is told to fail, then records the rest.
    /// </summary>
    public sealed class ScriptedSender : INotificationSender
    {
        private int _failuresLeft;
        private int _attempts;

        public ConcurrentQueue<Guid> Sent { get; } = new();

        public int Attempts => Volatile.Read(ref _attempts);

        public void FailNext(int count) => Volatile.Write(ref _failuresLeft, count);

        public Task SendAsync(Guid notificationId, Guid orderId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);
            if (Interlocked.Decrement(ref _failuresLeft) >= 0)
            {
                throw new TimeoutException("Simulated: the mail server did not answer.");
            }

            Sent.Enqueue(notificationId);
            return Task.CompletedTask;
        }
    }
}
