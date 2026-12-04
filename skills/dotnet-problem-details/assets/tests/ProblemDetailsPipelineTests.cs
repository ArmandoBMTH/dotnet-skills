using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace MyApp.Problems.Tests;

public sealed class ProblemDetailsPipelineTests
{
    private static readonly string[] s_duplicateCodes = ["Order.DuplicateNumber"];
    private static readonly string[] s_noLinesCodes = ["Order.NoLines"];
    private static readonly string?[] s_codesWithNull = [null, "Order.DuplicateNumber"];

    [Fact]
    public async Task Get_UnhandledException_Returns500WithoutTheExceptionContent()
    {
        await using WebApplication app = await StartAsync();

        HttpResponseMessage response = await app.GetTestClient().GetAsync("/boom", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("connection string", body, StringComparison.OrdinalIgnoreCase);
        using JsonDocument problem = JsonDocument.Parse(body);
        Assert.Equal("/boom", problem.RootElement.GetProperty("instance").GetString());
        Assert.True(problem.RootElement.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Get_UnhandledException_LogsTheExceptionOnce()
    {
        await using WebApplication app = await StartAsync();

        await app.GetTestClient().GetAsync("/boom", TestContext.Current.CancellationToken);

        FakeLogCollector logs = app.Services.GetRequiredService<FakeLogCollector>();
        FakeLogRecord error = Assert.Single(logs.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.IsType<InvalidOperationException>(error.Exception);
    }

    [Fact]
    public async Task Get_BadHttpRequestException_UsesItsStatusCode()
    {
        await using WebApplication app = await StartAsync();

        HttpResponseMessage response = await app.GetTestClient().GetAsync("/too-large", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.DoesNotContain("internal limit", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_ExceptionMappedByStatusCodeSelector_KeepsTheSelectedStatus()
    {
        await using WebApplication app = await StartAsync();

        HttpResponseMessage response = await app.GetTestClient().GetAsync("/timeout", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Get_NullAmongErrorCodes_SkipsItAndUsesTheCatalog()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/null-code");

        Assert.Equal("https://api.example.com/problems/Order.DuplicateNumber", problem.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Get_CustomizationRegisteredBefore_IsKept()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/duplicate");

        Assert.Equal("kept", problem.RootElement.GetProperty("earlier").GetString());
    }

    [Fact]
    public void AddStandardProblemDetails_CalledTwice_Throws()
    {
        ServiceCollection services = new();
        services.AddStandardProblemDetails();

        Assert.Throws<InvalidOperationException>(() => services.AddStandardProblemDetails());
    }

    [Fact]
    public async Task Get_RegisteredErrorCode_UsesTheCatalogTypeAndTitle()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/duplicate");

        Assert.Equal("https://api.example.com/problems/Order.DuplicateNumber", problem.RootElement.GetProperty("type").GetString());
        Assert.Equal("Duplicate order number", problem.RootElement.GetProperty("title").GetString());
        Assert.Equal("An order with that number already exists.", problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Get_CodeRegisteredForAnotherStatus_KeepsTheDefaultType()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/duplicate-as-422");

        Assert.Equal("https://tools.ietf.org/html/rfc4918#section-11.2", problem.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Get_RegisteredUnprocessableCode_ReplacesTheRfc4918DefaultType()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/no-lines");

        Assert.Equal("https://api.example.com/problems/Order.NoLines", problem.RootElement.GetProperty("type").GetString());
        Assert.Equal("Order without lines", problem.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Get_ExplicitType_IsNotReplaced()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/explicit-type");

        Assert.Equal("https://api.example.com/problems/custom", problem.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Get_UnknownRoute_Returns404Problem()
    {
        await using WebApplication app = await StartAsync();

        using JsonDocument problem = await GetProblemAsync(app, "/missing/resource");

        Assert.Equal(404, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Not Found", problem.RootElement.GetProperty("title").GetString());
        Assert.Equal("/missing/resource", problem.RootElement.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task Get_ClientAcceptsOnlyHtml_DoesNotReceiveJsonFromStatusCodePages()
    {
        await using WebApplication app = await StartAsync();
        using HttpRequestMessage request = new(HttpMethod.Get, "/missing");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        HttpResponseMessage response = await app.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Get_RateLimitExceeded_Returns429ProblemWithRetryAfter()
    {
        await using WebApplication app = await StartAsync();
        HttpClient client = app.GetTestClient();
        await client.GetAsync("/limited", TestContext.Current.CancellationToken);

        HttpResponseMessage response = await client.GetAsync("/limited", TestContext.Current.CancellationToken);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
        Assert.Equal(RateLimiterProblemDetails.TooManyRequestsType, problem.RootElement.GetProperty("type").GetString());
    }

    private static async Task<JsonDocument> GetProblemAsync(WebApplication app, string path)
    {
        HttpResponseMessage response = await app.GetTestClient().GetAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<WebApplication> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddFakeLogging();
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context => context.ProblemDetails.Extensions["earlier"] = "kept");
        ProblemTypeCatalog catalog = new ProblemTypeCatalog(new Uri("https://api.example.com/problems/"))
            .Add("Order.DuplicateNumber", "Duplicate order number", StatusCodes.Status409Conflict)
            .Add("Order.NoLines", "Order without lines", StatusCodes.Status422UnprocessableEntity);
        builder.Services.AddStandardProblemDetails(catalog);
        builder.Services.AddRateLimiter(options =>
        {
            options.OnRejected = RateLimiterProblemDetails.OnRejectedAsync;
            options.AddFixedWindowLimiter("one", window =>
            {
                window.PermitLimit = 1;
                window.Window = TimeSpan.FromMinutes(1);
                window.QueueLimit = 0;
            });
        });

        WebApplication app = builder.Build();
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            StatusCodeSelector = static exception => exception is TimeoutException
                ? StatusCodes.Status504GatewayTimeout
                : StatusCodes.Status500InternalServerError,
        });
        app.UseStatusCodePages();
        app.UseRateLimiter();
        app.MapGet("/boom", string () => throw new InvalidOperationException("Invalid connection string for the orders database."));
        app.MapGet("/too-large", string () => throw new BadHttpRequestException("Request body over the internal limit.", StatusCodes.Status413RequestEntityTooLarge));
        app.MapGet("/timeout", string () => throw new TimeoutException("The orders database did not answer."));
        app.MapGet("/null-code", () => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["errorCodes"] = s_codesWithNull }));
        app.MapGet("/duplicate", () => TypedResults.Problem(
            detail: "An order with that number already exists.",
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["errorCodes"] = s_duplicateCodes }));
        app.MapGet("/duplicate-as-422", () => TypedResults.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity,
            extensions: new Dictionary<string, object?> { ["errorCodes"] = s_duplicateCodes }));
        app.MapGet("/no-lines", () => TypedResults.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity,
            extensions: new Dictionary<string, object?> { ["errorCodes"] = s_noLinesCodes }));
        app.MapGet("/explicit-type", () => TypedResults.Problem(
            type: "https://api.example.com/problems/custom",
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["errorCodes"] = s_duplicateCodes }));
        app.MapGet("/limited", () => "ok").RequireRateLimiting("one");
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }
}
