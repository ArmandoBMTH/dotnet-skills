using System.Net;
using MyApp.Testing.Http;

namespace MyApp.Testing.Tests;

public sealed class StubHttpMessageHandlerTests
{
    private static readonly Uri s_baseAddress = new("https://directory.example.com/");

    [Fact]
    public async Task SendAsync_MatchingRoute_ReturnsItsResponseAndRecordsTheRequest()
    {
        using StubHttpMessageHandler stub = new();
        stub.On(HttpMethod.Post, "/rooms", HttpStatusCode.Created, new { id = 7 });
        using HttpClient client = new(stub) { BaseAddress = s_baseAddress };

        using HttpResponseMessage response = await client.PostAsync(new Uri("rooms", UriKind.Relative), new StringContent("{\"name\":\"A\"}"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("{\"id\":7}", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        RecordedRequest request = Assert.Single(stub.Requests);
        Assert.Equal("{\"name\":\"A\"}", request.Body);
    }

    [Fact]
    public async Task SendAsync_NoMatchingRoute_ThrowsInsteadOfReachingTheNetwork()
    {
        using StubHttpMessageHandler stub = new();
        stub.On(HttpMethod.Get, "/rooms/1", HttpStatusCode.OK);
        using HttpClient client = new(stub) { BaseAddress = s_baseAddress };

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.GetAsync(new Uri("rooms/2", UriKind.Relative), TestContext.Current.CancellationToken));

        Assert.Contains("GET /rooms/2", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_PrefixRouteOverriddenLater_UsesTheLastMatchingRoute()
    {
        using StubHttpMessageHandler stub = new();
        stub.On(HttpMethod.Get, "/rooms/*", HttpStatusCode.OK)
            .On(HttpMethod.Get, "/rooms/missing", HttpStatusCode.NotFound);
        using HttpClient client = new(stub) { BaseAddress = s_baseAddress };

        using HttpResponseMessage known = await client.GetAsync(new Uri("rooms/1?expand=true", UriKind.Relative), TestContext.Current.CancellationToken);
        using HttpResponseMessage missing = await client.GetAsync(new Uri("rooms/missing", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Reset_AfterRequests_RemovesRoutesAndRecordedRequests()
    {
        using StubHttpMessageHandler stub = new();
        stub.On(HttpMethod.Get, "/rooms/*", HttpStatusCode.OK);
        using HttpClient client = new(stub) { BaseAddress = s_baseAddress };
        using HttpResponseMessage response = await client.GetAsync(new Uri("rooms/1", UriKind.Relative), TestContext.Current.CancellationToken);

        stub.Reset();

        Assert.Empty(stub.Requests);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync(new Uri("rooms/1", UriKind.Relative), TestContext.Current.CancellationToken));
    }
}
