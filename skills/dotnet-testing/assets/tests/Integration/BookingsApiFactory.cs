using MyApp.Testing.Web;

namespace Sample.Bookings.Tests.Integration;

/// <summary>The bookings API with test authentication, a fake clock and a stubbed room directory.</summary>
/// <param name="connectionString">Connection string of the test database.</param>
public class BookingsApiFactory(string connectionString) : TestApplicationFactory<Program>
{
    /// <summary>Base address of the room directory; never reached, the stub answers.</summary>
    public const string RoomDirectoryUrl = "https://rooms.test/";

    /// <summary>Stubs the room directory so that every room exists; tests override single rooms.</summary>
    public void EveryRoomExists() => OutboundHttp.On(HttpMethod.Get, "/rooms/*", System.Net.HttpStatusCode.OK);

    /// <inheritdoc/>
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        WithSetting("ConnectionStrings:Bookings", connectionString);
        WithSetting("RoomDirectory:BaseUrl", RoomDirectoryUrl);
        base.ConfigureWebHost(builder);
    }
}

/// <summary>
/// The bookings API for tests that never reach the database (pipeline, authorization, validation): the
/// connection string points to a closed port, so an unexpected database call fails fast.
/// </summary>
public sealed class PipelineApiFactory()
    : BookingsApiFactory("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Timeout=1");
