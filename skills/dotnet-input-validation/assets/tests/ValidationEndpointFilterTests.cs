using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Validation.Http;

namespace MyApp.Validation.Tests;

public sealed class ValidationEndpointFilterTests
{
    [Fact]
    public async Task Post_InvalidBody_Returns400WithJsonPathsAndCodes()
    {
        await using WebApplication app = await StartAsync();
        HttpClient client = app.GetTestClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/contacts",
            new { email = "Name <user@example.com>", phone = "+14155550123" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("email", out _));
        Assert.Equal("Format.Email", problem.RootElement.GetProperty("errorCodes")[0].GetString());
    }

    [Fact]
    public async Task Post_ValidBody_RunsTheHandler()
    {
        await using WebApplication app = await StartAsync();
        HttpClient client = app.GetTestClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/contacts",
            new { email = "user@example.com", phone = "+14155550123" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Get_InvalidQueryParameters_Returns400()
    {
        await using WebApplication app = await StartAsync();
        HttpClient client = app.GetTestClient();

        HttpResponseMessage response = await client.GetAsync("/contacts?page=1&pageSize=500", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("pageSize", out _));
    }

    [Fact]
    public async Task WithValidation_EndpointWithoutTheValidatedParameter_FailsInsteadOfRejectingRequests()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<IValidator<CreateContactRequest>, CreateContactRequestValidator>();
        await using WebApplication app = builder.Build();
        app.MapPost("/misconfigured", () => TypedResults.NoContent()).WithValidation<CreateContactRequest>();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
            await app.GetTestClient().PostAsync("/misconfigured", null, TestContext.Current.CancellationToken);
        });
    }

    private static async Task<WebApplication> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<IValidator<CreateContactRequest>, CreateContactRequestValidator>();
        builder.Services.AddScoped<IValidator<ListContactsQuery>, ListContactsQueryValidator>();
        WebApplication app = builder.Build();
        app.MapPost("/contacts", (CreateContactRequest request) => TypedResults.NoContent())
            .WithValidation<CreateContactRequest>();
        app.MapGet("/contacts", ([AsParameters] ListContactsQuery query) => TypedResults.Ok(query.Page))
            .WithValidation<ListContactsQuery>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private sealed record CreateContactRequest(string Email, string? Phone);

    private sealed record ListContactsQuery(int Page = 1, int PageSize = 20);

    private sealed class CreateContactRequestValidator : AbstractValidator<CreateContactRequest>
    {
        public CreateContactRequestValidator()
        {
            RuleFor(request => request.Email).NotEmpty().Email();
            RuleFor(request => request.Phone).E164PhoneNumber();
        }
    }

    private sealed class ListContactsQueryValidator : AbstractValidator<ListContactsQuery>
    {
        public ListContactsQueryValidator()
        {
            RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
            RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
        }
    }
}
