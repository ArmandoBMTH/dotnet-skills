using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Sample.Bookings.Tests.Integration;

namespace Sample.Bookings.Tests.E2E;

/// <summary>
/// Runs the whole application on a real Kestrel port with a real PostgreSQL, so a real browser can use it;
/// only the room directory (another team's service) is stubbed.
/// </summary>
public sealed class BookingsAppFixture : IAsyncLifetime
{
    /// <summary>Gets the database.</summary>
    public BookingsDatabase Database { get; } = new();

    /// <summary>Gets the application host.</summary>
    public BookingsApiFactory Factory { get; private set; } = null!;

    /// <summary>Gets the address the browser opens.</summary>
    public Uri BaseAddress { get; private set; } = null!;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        await Database.InitializeAsync();
        Factory = new BookingsApiFactory(Database.ConnectionString);
        Factory.EveryRoomExists();

        // .NET 10: WebApplicationFactory can listen on a real port (0 = any free port) instead of TestServer.
        Factory.UseKestrel(0);
        Factory.StartServer();
        string address = Factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        BaseAddress = new Uri(address);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Database.DisposeAsync();
    }
}
