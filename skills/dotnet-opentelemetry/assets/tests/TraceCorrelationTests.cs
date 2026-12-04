using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging.Testing;

namespace MyApp.Observability.Tests;

public sealed class TraceCorrelationTests : IAsyncLifetime
{
    // ActivityListeners are process-wide: every test uses its own trace identifier and filters the spans by it.
    private readonly string _traceId = ActivityTraceId.CreateRandom().ToHexString();

    private readonly InventoryStub _inventory = new();
    private OrdersAppFactory _app = null!;

    [Fact]
    public async Task Ship_IncomingTraceparent_ContinuesTheTraceInSpansAndLogs()
    {
        HttpResponseMessage response = await ShipAsync(Guid.NewGuid(), Traceparent());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Activity server = await WaitForOrderServerSpanAsync();
        Assert.Equal(_traceId, server.TraceId.ToHexString());
        FakeLogRecord log = Assert.Single(_app.Logs.GetSnapshot(), record => record.Message.Contains("requested", StringComparison.Ordinal));
        Assert.Equal(_traceId, ScopeValue(log, "TraceId"));
    }

    [Fact]
    public async Task Ship_CallsInventory_SendsTheTraceToTheNextService()
    {
        await ShipAsync(Guid.NewGuid(), Traceparent());

        string traceparent = Assert.Single(_inventory.ReceivedTraceparents);
        Assert.Equal(_traceId, traceparent.Split('-')[1]);
    }

    [Fact]
    public async Task Ship_QueuedMessage_ConsumerSpanAndLogsJoinTheRequestTrace()
    {
        await ShipAsync(Guid.NewGuid(), Traceparent());

        Activity consumer = await WaitForAsync(() => SpansOfThisTest().FirstOrDefault(span => span.DisplayName == "process shipment"), "consumer span");
        Assert.Equal(_traceId, consumer.TraceId.ToHexString());
        Assert.Equal(ActivityKind.Consumer, consumer.Kind);
        FakeLogRecord processed = await WaitForAsync(() => _app.Logs.GetSnapshot().FirstOrDefault(record =>
            record.Message.EndsWith("processed", StringComparison.Ordinal) && ScopeValue(record, "TraceId") == _traceId), "consumer log");
        Assert.Equal(_traceId, ScopeValue(processed, "TraceId"));
    }

    [Fact]
    public async Task Ship_AnyResponse_CarriesTheServerTraceparentInServerTiming()
    {
        HttpResponseMessage response = await ShipAsync(Guid.NewGuid(), Traceparent());

        string serverTiming = Assert.Single(response.Headers.GetValues("Server-Timing"));
        Activity server = await WaitForOrderServerSpanAsync();
        Assert.Equal($"traceparent;desc=\"{server.Id}\"", serverTiming);
    }

    public async ValueTask InitializeAsync()
    {
        await _inventory.StartAsync();
        _app = new OrdersAppFactory(new Dictionary<string, string?> { ["Inventory:BaseUrl"] = _inventory.BaseAddress.ToString() });
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _inventory.DisposeAsync();
    }

    private static string? ScopeValue(FakeLogRecord record, string key) =>
        record.Scopes.OfType<IEnumerable<KeyValuePair<string, object?>>>()
            .SelectMany(scope => scope)
            .FirstOrDefault(pair => pair.Key == key).Value?.ToString();

    // The response can reach the client before the server span ends and is exported: wait for it with a deadline.
    private static async Task<T> WaitForAsync<T>(Func<T?> probe, string what)
        where T : class
    {
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            if (probe() is T value)
            {
                return value;
            }

            Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(5), $"No {what} within 5 seconds.");

            // audit-tests: ignore TS004 (polling interval while spans and logs are exported in the background).
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }

    private Task<Activity> WaitForOrderServerSpanAsync() =>
        WaitForAsync(() => SpansOfThisTest().FirstOrDefault(span =>
            span.Kind == ActivityKind.Server && span.DisplayName.Contains("/api/orders/", StringComparison.Ordinal)), "server span");

    private string Traceparent() => $"00-{_traceId}-b7ad6b7169203331-01";

    private IEnumerable<Activity> SpansOfThisTest() => _app.Spans.Snapshot().Where(span => span.TraceId.ToHexString() == _traceId);

    private async Task<HttpResponseMessage> ShipAsync(Guid orderId, string traceparent)
    {
        using HttpClient client = _app.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, $"/api/orders/{orderId}/shipments");
        request.Headers.Add("traceparent", traceparent);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
