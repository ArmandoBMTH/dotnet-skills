using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.ServerSentEvents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging.Abstractions;
using MyApp.ServerSentEvents.Client;

namespace MyApp.ServerSentEvents.Tests;

public sealed class SseClientTests : IAsyncLifetime
{
    private readonly ConcurrentQueue<string?> _receivedPositions = new();
    private WebApplication _server = null!;
    private int _connections;
    private int _busyConnections;
    private int _slowCallerConnections;
    private string? _accept;

    [Fact]
    public async Task ReadAsync_ServerEndsTheStream_ReconnectsWithTheLastEventIdUntil204()
    {
        List<SseItem<string>> events = await ReadAllAsync("/resumable");

        Assert.Equal(["1", "2"], events.Select(item => item.EventId));
        Assert.Equal([null, "1", "2"], _receivedPositions);
        Assert.Contains("application/problem+json", _accept, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadAsync_Heartbeats_AreNotReturned()
    {
        List<SseItem<string>> events = await ReadAllAsync("/with-heartbeats");

        Assert.Equal(["changed"], events.Select(item => item.EventType));
    }

    [Fact]
    public async Task ReadAsync_ServiceUnavailable_RetriesAndReadsTheStream()
    {
        List<SseItem<string>> events = await ReadAllAsync("/busy-once");

        Assert.Single(events);
        Assert.Equal(3, _busyConnections);
    }

    [Fact]
    public async Task ReadAsync_SlowCaller_IsNotMistakenForASilentConnection()
    {
        SseClientOptions options = NewOptions();
        options.IdleTimeout = TimeSpan.FromMilliseconds(300);
        SseClient client = new(_server.GetTestClient(), options, TimeProvider.System, NullLogger<SseClient>.Instance);
        List<string?> ids = [];

        await foreach (SseItem<string> item in client.ReadAsync(new Uri("/slow-caller", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken))
        {
            ids.Add(item.EventId);

            // audit-tests: ignore TS004 (the caller's own processing time is what the test is about).
            await Task.Delay(TimeSpan.FromMilliseconds(600), TestContext.Current.CancellationToken);
        }

        Assert.Equal(["1", "2", "3"], ids);
    }

    [Fact]
    public async Task ReadAsync_NotFound_ThrowsWithTheStatusCode()
    {
        HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(() => ReadAllAsync("/missing"));

        Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
    }

    [Fact]
    public async Task ReadAsync_EventLargerThanTheLimit_Throws()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAllAsync("/huge"));
    }

    [Fact]
    public async Task ReadAsync_NotAnEventStream_Throws()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => ReadAllAsync("/json"));
    }

    public async ValueTask InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        _server = builder.Build();

        _server.MapGet("/resumable", (HttpRequest request) =>
        {
            _receivedPositions.Enqueue(request.Headers[LastEventId.HeaderName].FirstOrDefault());
            _accept = request.Headers.Accept.ToString();
            return Interlocked.Increment(ref _connections) switch
            {
                // audit-sse: ignore SSE004 (in-memory endpoints that drive the client tests).
                1 => TypedResults.ServerSentEvents(Items(new SseItem<string>("a", "changed") { EventId = "1" })),
                2 => TypedResults.ServerSentEvents(Items(new SseItem<string>("b", "changed") { EventId = "2" })),
                _ => (IResult)TypedResults.NoContent(),
            };
        });
        _server.MapGet("/with-heartbeats", () => Interlocked.Increment(ref _connections) == 1
            ? TypedResults.ServerSentEvents(Items(new SseItem<string>(string.Empty, "heartbeat"), new SseItem<string>("{}", "changed")))
            : (IResult)TypedResults.NoContent());
        _server.MapGet("/busy-once", () => Interlocked.Increment(ref _busyConnections) switch
        {
            1 => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable),
            2 => TypedResults.ServerSentEvents(Items(new SseItem<string>("{}", "changed"))),
            _ => (IResult)TypedResults.NoContent(),
        });
        _server.MapGet("/slow-caller", () => Interlocked.Increment(ref _slowCallerConnections) == 1
            ? TypedResults.ServerSentEvents(SpacedItems(3, TimeSpan.FromMilliseconds(100)))
            : (IResult)TypedResults.NoContent());
        _server.MapGet("/missing", () => TypedResults.NotFound());
        _server.MapGet("/huge", () => TypedResults.ServerSentEvents(Items(new SseItem<string>(new string('x', 4096), "changed"))));
        _server.MapGet("/json", () => TypedResults.Ok(new { value = 1 }));
        await _server.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    private async Task<List<SseItem<string>>> ReadAllAsync(string path)
    {
        SseClient client = new(_server.GetTestClient(), NewOptions(), TimeProvider.System, NullLogger<SseClient>.Instance);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        List<SseItem<string>> events = [];
        await foreach (SseItem<string> item in client.ReadAsync(new Uri(path, UriKind.Relative), cancellationToken: timeout.Token))
        {
            events.Add(item);
        }

        return events;
    }

    private static SseClientOptions NewOptions() => new()
    {
        MaxEventBytes = 1024,
        ReconnectionDelay = TimeSpan.FromMilliseconds(10),
        MaxReconnectionDelay = TimeSpan.FromMilliseconds(50),
    };

    // Events arrive while the caller is still busy with the previous one, so the client must read again after it.
    private static async IAsyncEnumerable<SseItem<string>> SpacedItems(int count, TimeSpan gap)
    {
        for (int index = 1; index <= count; index++)
        {
            yield return new SseItem<string>("{}", "changed") { EventId = index.ToString(CultureInfo.InvariantCulture) };

            // audit-tests: ignore TS004 (the server's pace is part of the scenario).
            await Task.Delay(gap);
        }
    }

    private static async IAsyncEnumerable<SseItem<string>> Items(SseItem<string> first, params SseItem<string>[] rest)
    {
        await Task.Yield();
        yield return first;
        foreach (SseItem<string> item in rest)
        {
            yield return item;
        }
    }
}
