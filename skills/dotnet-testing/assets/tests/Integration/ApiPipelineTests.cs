using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Testing.Web;

namespace Sample.Bookings.Tests.Integration;

// What the HTTP pipeline adds on top of the domain: authorization, binding, validation responses and calls
// to other services. These tests never reach the database, so they run without Docker. Not tested here:
// the rules already covered by unit tests, one by one; one request proves they are wired to HTTP.
public sealed class ApiPipelineTests(PipelineApiFactory factory) : IClassFixture<PipelineApiFactory>
{
    private static readonly TestUser s_alice = TestUser.Create("alice");

    [Fact]
    public void Endpoints_EveryApiRoute_RequiresAuthorization()
    {
        // One test protects every current and future endpoint from a forgotten RequireAuthorization().
        EndpointDataSource endpoints = factory.Services.GetRequiredService<EndpointDataSource>();

        string[] unprotected = [.. endpoints.Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api", StringComparison.Ordinal) == true)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAuthorizeData>() is null || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.DisplayName ?? endpoint.RoutePattern.RawText!)];

        Assert.NotEmpty(endpoints.Endpoints);
        Assert.Empty(unprotected);
    }

    [Fact]
    public async Task Book_Anonymous_Returns401()
    {
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/bookings", new { roomId = Guid.NewGuid(), slotStart = "2030-01-07T11:00:00Z" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Book_BrokenRules_Returns400WithAFieldErrorForEachRule()
    {
        using HttpClient client = factory.CreateClientAs(s_alice);
        string slotInThePast = factory.Clock.GetUtcNow().AddHours(-2).ToString("O", System.Globalization.CultureInfo.InvariantCulture);

        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/bookings", new { roomId = Guid.Empty, slotStart = slotInThePast }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        HttpValidationProblemDetails? problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(["roomId", "slotStart"], problem.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Book_RoomUnknownToTheDirectory_Returns404AndAsksTheDirectoryOnce()
    {
        Guid roomId = Guid.NewGuid();
        factory.OutboundHttp.On(HttpMethod.Get, $"/rooms/{roomId}", HttpStatusCode.NotFound);
        using HttpClient client = factory.CreateClientAs(s_alice);
        DateTimeOffset nextHour = NextFullHour(factory.Clock.GetUtcNow());

        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/bookings", new { roomId, slotStart = nextHour }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Single(factory.OutboundHttp.Requests, request => request.RequestUri.AbsolutePath == $"/rooms/{roomId}");
    }

    private static DateTimeOffset NextFullHour(DateTimeOffset now) =>
        new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(1);
}
