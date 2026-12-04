using System.Net;
using System.Net.Http.Json;
using MyApp.Testing.Web;

namespace Sample.Bookings.Tests.Integration;

// Behavior that only exists with the real database: the unique index under concurrency, UTC round trips,
// and the state a request leaves behind. Each test starts from empty tables (BookingsApi.ResetAsync).
[Collection(nameof(BookingsApiCollectionDefinition))]
public sealed class BookingPersistenceTests(BookingsApi api) : IAsyncLifetime
{
    private static readonly TestUser s_alice = TestUser.Create("alice");
    private static readonly TestUser s_bob = TestUser.Create("bob");
    private readonly Guid _roomId = Guid.NewGuid();

    public async ValueTask InitializeAsync() => await api.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Book_FreeSlot_Returns201AndTheBookingCanBeReadBack()
    {
        using HttpClient client = api.Factory.CreateClientAs(s_alice);
        DateTimeOffset slot = NextFullHour();

        using HttpResponseMessage created = await BookAsync(client, slot);
        BookingResponse? booking = await created.Content.ReadFromJsonAsync<BookingResponse>(TestContext.Current.CancellationToken);
        BookingResponse? stored = await client.GetFromJsonAsync<BookingResponse>(created.Headers.Location, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(booking);
        Assert.Equal(booking, stored);
        Assert.Equal(slot, stored!.SlotStart);
    }

    [Fact]
    public async Task Book_SameSlotConcurrently_ExactlyOneRequestWins()
    {
        // Ten users press "Book" at once: only the unique index can guarantee a single winner.
        DateTimeOffset slot = NextFullHour();
        HttpClient[] clients = [.. Enumerable.Range(0, 10).Select(index => api.Factory.CreateClientAs(TestUser.Create($"user-{index}")))];

        HttpResponseMessage[] responses = await Task.WhenAll(clients.Select(client => BookAsync(client, slot)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.Created),
            response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }

        foreach (HttpClient client in clients)
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task Cancel_ByAnotherUser_Returns403AndKeepsTheBooking()
    {
        using HttpClient alice = api.Factory.CreateClientAs(s_alice);
        using HttpClient bob = api.Factory.CreateClientAs(s_bob);
        using HttpResponseMessage created = await BookAsync(alice, NextFullHour());

        using HttpResponseMessage cancelled = await bob.DeleteAsync(created.Headers.Location, TestContext.Current.CancellationToken);
        using HttpResponseMessage stillThere = await alice.GetAsync(created.Headers.Location, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, cancelled.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stillThere.StatusCode);
    }

    [Fact]
    public async Task Cancel_AfterTheSlotStarted_Returns409()
    {
        using HttpClient client = api.Factory.CreateClientAs(s_alice);
        using HttpResponseMessage created = await BookAsync(client, NextFullHour());

        api.Factory.Clock.Advance(TimeSpan.FromHours(1));
        using HttpResponseMessage cancelled = await client.DeleteAsync(created.Headers.Location, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, cancelled.StatusCode);
    }

    [Fact]
    public async Task Cancel_ByTheOwner_FreesTheSlotForSomeoneElse()
    {
        using HttpClient alice = api.Factory.CreateClientAs(s_alice);
        using HttpClient bob = api.Factory.CreateClientAs(s_bob);
        DateTimeOffset slot = NextFullHour();
        using HttpResponseMessage created = await BookAsync(alice, slot);

        using HttpResponseMessage cancelled = await alice.DeleteAsync(created.Headers.Location, TestContext.Current.CancellationToken);
        using HttpResponseMessage rebooked = await BookAsync(bob, slot);

        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
        Assert.Equal(HttpStatusCode.Created, rebooked.StatusCode);
    }

    private Task<HttpResponseMessage> BookAsync(HttpClient client, DateTimeOffset slot) =>
        client.PostAsJsonAsync("/api/bookings", new BookSlotRequest(_roomId, slot), TestContext.Current.CancellationToken);

    // The shared clock only moves forward, so every test books relative to the current fake time.
    private DateTimeOffset NextFullHour()
    {
        DateTimeOffset now = api.Factory.Clock.GetUtcNow();
        return new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(1);
    }
}
