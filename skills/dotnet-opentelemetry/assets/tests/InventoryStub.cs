using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Observability.Tests;

/// <summary>
/// A second service on a real Kestrel port, so the sample's HttpClient goes through the real network stack, which is
/// where the <c>traceparent</c> header is added. It records the trace context it receives.
/// </summary>
public sealed class InventoryStub : IAsyncDisposable
{
    private WebApplication? _app;

    public ConcurrentQueue<string> ReceivedTraceparents { get; } = new();

    public ConcurrentQueue<(string TraceState, string Baggage)> ReceivedContext { get; } = new();

    public Uri BaseAddress { get; private set; } = null!;

    public async Task StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.MapPost("/api/inventory/{orderId}/reservations", (Guid orderId, HttpRequest request) =>
        {
            ReceivedTraceparents.Enqueue(request.Headers["traceparent"].ToString());
            ReceivedContext.Enqueue((request.Headers["tracestate"].ToString(), request.Headers["baggage"].ToString()));
            return TypedResults.Ok(new { orderId, items = 2 });
        });
        await _app.StartAsync(TestContext.Current.CancellationToken);
        string address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        BaseAddress = new Uri(address + "/");
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
