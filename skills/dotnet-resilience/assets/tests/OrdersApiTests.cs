using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sample.Orders;

namespace MyApp.Resilience.Tests;

/// <summary>
/// The sample end to end: an idempotent order endpoint over a flaky dependency, 503 with <c>Retry-After</c> when the
/// dependency is down, and an outbox worker that survives sender failures.
/// </summary>
public sealed class OrdersApiTests(OrdersDatabaseServer database) : IClassFixture<OrdersDatabaseServer>, IDisposable
{
    private readonly OrdersAppFactory _app = new(database);

    [Fact]
    public async Task PutOrder_InventoryFailsOnce_CreatesOneOrderAndReservesWithTheOrderIdAsKey()
    {
        _app.InventoryBehavior = (attempt, _, _) => Task.FromResult(new HttpResponseMessage(attempt == 1 ? HttpStatusCode.BadGateway : HttpStatusCode.Created));
        HttpClient client = _app.CreateClient();
        Guid orderId = Guid.NewGuid();

        using HttpResponseMessage response = await client.PutAsJsonAsync($"/api/orders/{orderId}", new { sku = "SKU-1", quantity = 2 }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, _app.Inventory.Received.Count);
        Assert.All(_app.Inventory.Received, request => Assert.Equal(orderId.ToString("D"), request.IdempotencyKey));
        Assert.Equal(1, await CountOrdersAsync());
    }

    [Fact]
    public async Task PutOrder_SentAgain_ReturnsTheSameOrderWithoutAnotherReservation()
    {
        HttpClient client = _app.CreateClient();
        Guid orderId = Guid.NewGuid();
        object body = new { sku = "SKU-1", quantity = 2 };

        using HttpResponseMessage first = await client.PutAsJsonAsync($"/api/orders/{orderId}", body, TestContext.Current.CancellationToken);
        using HttpResponseMessage again = await client.PutAsJsonAsync($"/api/orders/{orderId}", body, TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (first.StatusCode, again.StatusCode));
        Assert.Single(_app.Inventory.Received);
        Assert.Equal(1, await CountOrdersAsync());
    }

    [Fact]
    public async Task PutOrder_SameIdWithOtherContent_Returns409()
    {
        HttpClient client = _app.CreateClient();
        Guid orderId = Guid.NewGuid();

        using HttpResponseMessage first = await client.PutAsJsonAsync($"/api/orders/{orderId}", new { sku = "SKU-1", quantity = 2 }, TestContext.Current.CancellationToken);
        using HttpResponseMessage conflicting = await client.PutAsJsonAsync($"/api/orders/{orderId}", new { sku = "SKU-1", quantity = 3 }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, conflicting.StatusCode);
    }

    [Fact]
    public async Task Availability_InventoryDown_Returns503WithRetryAfterAndStopsCallingOnceTheCircuitOpens()
    {
        _app.InventoryBehavior = (_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        HttpClient client = _app.CreateClient();

        for (int call = 0; call < 3; call++)
        {
            using HttpResponseMessage failed = await client.GetAsync("/api/products/SKU-1/availability", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        }

        int attemptsBefore = _app.Inventory.Received.Count;
        using HttpResponseMessage response = await client.GetAsync("/api/products/SKU-1/availability", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(response.Headers.RetryAfter?.Delta);
        Assert.Equal(attemptsBefore, _app.Inventory.Received.Count);
    }

    [Fact]
    public async Task Notification_SenderFailsTwice_IsSentOnceThroughTheRetries()
    {
        _app.Sender.FailNext(2);
        HttpClient client = _app.CreateClient();

        using HttpResponseMessage response = await client.PutAsJsonAsync($"/api/orders/{Guid.NewGuid()}", new { sku = "SKU-1", quantity = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // The dispatcher polls every 2 seconds.
        for (int wait = 0; wait < 100 && _app.Sender.Sent.IsEmpty; wait++)
        {
            // audit-tests: ignore TS004 (polling interval while the dispatcher runs on its own schedule).
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Single(_app.Sender.Sent);
        Assert.Equal(3, _app.Sender.Attempts);
    }

    [Fact]
    public async Task PutOrder_InventoryRejectsTheRequest_Returns500NotAnOutage()
    {
        _app.InventoryBehavior = (_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        HttpClient client = _app.CreateClient();

        using HttpResponseMessage response = await client.PutAsJsonAsync($"/api/orders/{Guid.NewGuid()}", new { sku = "SKU-1", quantity = 1 }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Null(response.Headers.RetryAfter);
        Assert.Single(_app.Inventory.Received);
    }

    [Fact]
    public async Task HealthEndpoints_InventoryCircuitOpen_LivenessAndReadinessStayHealthy()
    {
        _app.InventoryBehavior = (_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        HttpClient client = _app.CreateClient();
        for (int call = 0; call < 3; call++)
        {
            using HttpResponseMessage failed = await client.GetAsync("/api/products/SKU-1/availability", TestContext.Current.CancellationToken);
        }

        int attemptsBefore = _app.Inventory.Received.Count;
        using HttpResponseMessage stillDown = await client.GetAsync("/api/products/SKU-1/availability", TestContext.Current.CancellationToken);
        using HttpResponseMessage live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using HttpResponseMessage ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(attemptsBefore, _app.Inventory.Received.Count);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, stillDown.StatusCode);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (live.StatusCode, ready.StatusCode));
    }

    public void Dispose() => _app.Dispose();

    private async Task<int> CountOrdersAsync()
    {
        using IServiceScope scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Orders.CountAsync(TestContext.Current.CancellationToken);
    }
}
