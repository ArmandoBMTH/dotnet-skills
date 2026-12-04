namespace Sample.Bookings.Tests.Integration;

/// <summary>
/// One PostgreSQL container and one application host shared by every test of the collection; each test
/// starts from empty tables and a clean stub.
/// </summary>
public sealed class BookingsApi : IAsyncLifetime
{
    /// <summary>Gets the database.</summary>
    public BookingsDatabase Database { get; } = new();

    /// <summary>Gets the application host; created after the database starts.</summary>
    public BookingsApiFactory Factory { get; private set; } = null!;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        await Database.InitializeAsync();
        Factory = new BookingsApiFactory(Database.ConnectionString);
    }

    /// <summary>Deletes the data and the stubbed routes left by the previous test.</summary>
    /// <returns>A task that completes when the state is clean.</returns>
    public async Task ResetAsync()
    {
        await Database.ResetAsync(TestContext.Current.CancellationToken);
        Factory.OutboundHttp.Reset();
        Factory.EveryRoomExists();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Database.DisposeAsync();
    }
}

/// <summary>Tests that share the bookings API; they run one after another because they share the database.</summary>
[CollectionDefinition(nameof(BookingsApiCollectionDefinition))]
public sealed class BookingsApiCollectionDefinition : ICollectionFixture<BookingsApi>;
