using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterprisePlatform.Testing.Factories;

namespace EnterprisePlatform.Modules.Orders.Presentation.FunctionalTests;

// The journeys of the orders module through the real pipeline: authentication, permissions, validation, Problem Details,
// both modules' schemas and the outbox delivering the orders module's event to the catalog.
public sealed class OrderJourneyTests(PlatformDatabase database) : IAsyncLifetime
{
    private static readonly TestUser s_catalogManager = TestUser.Create("manager-1", "write:catalog", "read:catalog");
    private static readonly TestUser s_ana = TestUser.Create("ana", "write:orders", "read:orders");
    private static readonly TestUser s_bob = TestUser.Create("bob", "write:orders", "read:orders");
    private PlatformApplicationFactory<Program> _app = null!;

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync(TestContext.Current.CancellationToken);
        _app = new PlatformApplicationFactory<Program>(database.ConnectionString);
    }

    [Fact]
    public async Task CreateOrder_KnownProduct_Returns201AndTheCatalogRecordsTheSaleOnceTheOutboxIsPublished()
    {
        Guid productId = await CreateProductAsync("LAMP-1", 25m);

        using HttpResponseMessage created = await PlaceOrderAsync(s_ana, productId, quantity: 2);
        JsonElement order = await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        await _app.PublishOutboxesAsync(TestContext.Current.CancellationToken);
        await _app.PublishOutboxesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(50m, order.GetProperty("total").GetDecimal());
        JsonElement product = await _app.CreateClientAs(s_catalogManager)
            .GetFromJsonAsync<JsonElement>($"/api/v1/products/{productId}", TestContext.Current.CancellationToken);
        Assert.Equal(2, product.GetProperty("unitsSold").GetInt32());
    }

    [Fact]
    public async Task CreateOrder_CallerWithoutPermission_Returns403()
    {
        Guid productId = await CreateProductAsync("LAMP-1", 25m);

        using HttpResponseMessage response = await PlaceOrderAsync(TestUser.Create("viewer", "read:orders"), productId, quantity: 1);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_UnknownProduct_Returns422WithTheErrorCode()
    {
        using HttpResponseMessage response = await PlaceOrderAsync(s_ana, Guid.NewGuid(), quantity: 1);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Order.UnknownProduct", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelOrder_Twice_SecondReturns409()
    {
        Guid orderId = await PlaceOrderIdAsync(s_ana);
        HttpClient client = _app.CreateClientAs(s_ana);

        using HttpResponseMessage first = await client.PostAsync(new Uri($"/api/v1/orders/{orderId}/cancellation", UriKind.Relative), null, TestContext.Current.CancellationToken);
        using HttpResponseMessage second = await client.PostAsync(new Uri($"/api/v1/orders/{orderId}/cancellation", UriKind.Relative), null, TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
    }

    [Fact]
    public async Task GetOrderById_AnotherCustomer_Returns404()
    {
        Guid orderId = await PlaceOrderIdAsync(s_ana);

        using HttpResponseMessage response = await _app.CreateClientAs(s_bob)
            .GetAsync(new Uri($"/api/v1/orders/{orderId}", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderSummary_MobileClient_ReturnsOnlyStatusAndTotal()
    {
        Guid orderId = await PlaceOrderIdAsync(s_ana);

        JsonElement summary = await _app.CreateClientAs(s_ana)
            .GetFromJsonAsync<JsonElement>($"/api/v1/mobile/orders/{orderId}/summary", TestContext.Current.CancellationToken);

        Assert.Equal(["id", "status", "total"], summary.EnumerateObject().Select(member => member.Name));
        Assert.Equal("Pending", summary.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Probes_AnonymousCaller_Return200(string path)
    {
        using HttpResponseMessage response = await _app.CreateClient().GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private async Task<Guid> CreateProductAsync(string sku, decimal price)
    {
        using HttpResponseMessage response = await _app.CreateClientAs(s_catalogManager)
            .PostAsJsonAsync("/api/v1/web/products", new { sku, name = "Desk lamp", price }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> PlaceOrderAsync(TestUser user, Guid productId, int quantity) =>
        _app.CreateClientAs(user).PostAsJsonAsync(
            "/api/v1/web/orders",
            new
            {
                shippingAddress = new { street = "Main St 1", city = "Springfield", postalCode = "12345", countryCode = "US" },
                lines = new[] { new { productId, quantity } },
            },
            TestContext.Current.CancellationToken);

    private async Task<Guid> PlaceOrderIdAsync(TestUser user)
    {
        Guid productId = await CreateProductAsync("LAMP-1", 25m);
        using HttpResponseMessage response = await PlaceOrderAsync(user, productId, quantity: 1);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }
}
