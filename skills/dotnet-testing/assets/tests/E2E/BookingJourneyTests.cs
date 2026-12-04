using System.Globalization;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit.v3;
using MyApp.Testing.Web;

namespace Sample.Bookings.Tests.E2E;

// One journey that a user would notice first if it broke: book a room from the page and be told when the
// slot is taken. It proves the page, the JavaScript, the API, authentication and the database work
// together. Every rule variation stays in unit and integration tests: E2E tests are slow and costly.
public sealed class BookingJourneyTests(BookingsAppFixture app) : PageTest, IClassFixture<BookingsAppFixture>
{
    public override BrowserNewContextOptions ContextOptions() => new()
    {
        BaseURL = app.BaseAddress.ToString(),
        ExtraHTTPHeaders = TestAuthentication.HeadersFor(TestUser.Create("alice")),
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true });
    }

    public override async ValueTask DisposeAsync()
    {
        // Keep the trace only for failures: open it with "pwsh playwright.ps1 show-trace <file>".
        bool failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        string? path = failed
            ? Path.Combine(AppContext.BaseDirectory, "playwright-traces", $"{TestContext.Current.Test?.UniqueID}.zip")
            : null;
        await Context.Tracing.StopAsync(new() { Path = path });
        await base.DisposeAsync();
    }

    [Fact]
    public async Task BookingASlot_ShowsTheConfirmation_AndTheSameSlotCannotBeBookedAgain()
    {
        DateTimeOffset now = app.Factory.Clock.GetUtcNow();
        DateTimeOffset slot = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(1);
        ILocator status = Page.GetByRole(AriaRole.Status);
        ILocator book = Page.GetByRole(AriaRole.Button, new() { Name = "Book" });

        await Page.GotoAsync("/");
        await Page.GetByLabel("Room").FillAsync(Guid.NewGuid().ToString());
        await Page.GetByLabel("Slot start (UTC)").FillAsync(slot.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
        await book.ClickAsync();
        await Expect(status).ToContainTextAsync("Booked for");

        await book.ClickAsync();
        await Expect(status).ToHaveTextAsync("The slot is already booked.");
    }
}
