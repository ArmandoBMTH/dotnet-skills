using System.Diagnostics;
using System.Net;

namespace MyApp.Observability.Tests;

// Sampling is the combined decision of every listener in the process, and TrustRemoteBaggage replaces a process-wide
// propagator: these tests run alone, after the parallel ones.
[Collection(SamplingTestGroup.Name)]
public sealed class SamplingAndResilienceTests : IAsyncLifetime
{
    // ActivityListeners are process-wide: every test uses its own trace identifier and filters the spans by it.
    private readonly string _traceId = ActivityTraceId.CreateRandom().ToHexString();

    private readonly InventoryStub _inventory = new();

    [Fact]
    public async Task Ship_TrustedCallerSampledTheTrace_RecordsItDespiteRatioZero()
    {
        await using OrdersAppFactory app = NewApp(new() { ["Observability:SampleRatio"] = "0", ["Observability:TrustRemoteSampling"] = "true" });

        await ShipAsync(app, Traceparent("01"));

        long start = Stopwatch.GetTimestamp();
        while (!SpansOfThisTest(app).Any(span => span.Kind == ActivityKind.Server))
        {
            Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(5), "The trusted trace was not recorded.");

            // audit-tests: ignore TS004 (polling interval while the server span is exported).
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Ship_InventoryRefusesConnections_Returns503WithRetryAfterNotAConflict()
    {
        // An outage of a dependency is not a business refusal: 503 with Retry-After, as in dotnet-resilience.
        await using OrdersAppFactory app = new(new Dictionary<string, string?> { ["Inventory:BaseUrl"] = "http://127.0.0.1:1/" });

        using HttpResponseMessage response = await ShipAsync(app, Traceparent("01"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task Ship_CollectorRefusesConnections_SucceedsAndStillWritesLogs()
    {
        // Port 1 refuses connections: the exporter fails in the background, the application is not affected.
        await using OrdersAppFactory app = NewApp(new() { [ObservabilityHostApplicationBuilderExtensions.OtlpEndpointVariable] = "http://127.0.0.1:1" });

        HttpResponseMessage response = await ShipAsync(app, Traceparent("01"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains(app.Logs.GetSnapshot(), record => record.Message.Contains("requested", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ship_UntrustedBaggage_ForwardsOnlyTheTraceparent()
    {
        await using OrdersAppFactory app = NewApp(new() { ["Observability:TrustRemoteBaggage"] = "false" });

        await ShipAsync(app, Traceparent("01"), ("tracestate", "vendor=chosen-by-client"), ("baggage", "role=admin"));

        string traceparent = Assert.Single(_inventory.ReceivedTraceparents);
        Assert.Equal(_traceId, traceparent.Split('-')[1]);
        Assert.Equal((string.Empty, string.Empty), Assert.Single(_inventory.ReceivedContext));
    }

    [Fact]
    public async Task Ship_TraceNotSampled_StillWritesItsLogs()
    {
        await using OrdersAppFactory app = NewApp(new() { ["Observability:SampleRatio"] = "0" });

        await ShipAsync(app, Traceparent("00"));

        Assert.Contains(app.Logs.GetSnapshot(), record => record.Message.Contains("requested", StringComparison.Ordinal));
    }

    public async ValueTask InitializeAsync() => await _inventory.StartAsync();

    public async ValueTask DisposeAsync() => await _inventory.DisposeAsync();

    private static async Task<HttpResponseMessage> ShipAsync(OrdersAppFactory app, string traceparent, params (string Name, string Value)[] headers)
    {
        using HttpClient client = app.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, $"/api/orders/{Guid.NewGuid()}/shipments");
        request.Headers.Add("traceparent", traceparent);
        foreach ((string name, string value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private string Traceparent(string flags) => $"00-{_traceId}-b7ad6b7169203331-{flags}";

    private IEnumerable<Activity> SpansOfThisTest(OrdersAppFactory app) => app.Spans.Snapshot().Where(span => span.TraceId.ToHexString() == _traceId);

    private OrdersAppFactory NewApp(Dictionary<string, string?> settings)
    {
        settings["Inventory:BaseUrl"] = _inventory.BaseAddress.ToString();
        return new OrdersAppFactory(settings);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SamplingTestGroup
{
    public const string Name = "Sampling and propagation (not parallel)";
}
