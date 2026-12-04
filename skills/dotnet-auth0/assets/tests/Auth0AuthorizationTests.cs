using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Identity.Tests;

public sealed class Auth0AuthorizationTests(Auth0ApiFactory api) : IClassFixture<Auth0ApiFactory>
{
    [Fact]
    public async Task Me_WithoutToken_Returns401WithBearerChallenge()
    {
        using HttpClient client = api.ClientWithToken(null);

        using HttpResponseMessage response = await client.GetAsync(new Uri("/api/me", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
    }

    [Fact]
    public async Task Me_WebBackendForFrontendToken_ReturnsTheUserFromTheTokenClaims()
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(roles: ["sales"], permissions: ["read:orders"]));

        UserProfileResponse? profile = await client.GetFromJsonAsync<UserProfileResponse>("/api/me", TestContext.Current.CancellationToken);

        Assert.Equal("auth0|6553da60a54af58e29493993", profile!.Id);
        Assert.Equal("WebBackendForFrontend", profile.Client);
        Assert.Equal(["sales"], profile.Roles);
        Assert.Equal(["create:orders", "read:orders"], profile.Permissions);
        Assert.Equal("user@example.com", profile.Email);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("another-audience")]
    [InlineData("another-key")]
    [InlineData("hs256")]
    [InlineData("id-token")]
    public async Task Me_InvalidToken_Returns401(string kind)
    {
        string token = kind switch
        {
            // Expired 2 minutes ago: accepted with the SDK's default 5-minute clock skew, refused with the kit's 30 seconds.
            "expired" => Auth0TestTokens.User(expiresIn: TimeSpan.FromMinutes(-2)),
            "another-audience" => Auth0TestTokens.User(audience: "https://another-api.example.com"),
            "another-key" => Auth0TestTokens.SignedWithAnotherKey(),
            "hs256" => Auth0TestTokens.SymmetricallySigned(),
            _ => Auth0TestTokens.IdToken(),
        };
        using HttpClient client = api.ClientWithToken(token);

        using HttpResponseMessage response = await client.GetAsync(new Uri("/api/me", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(new[] { "read:orders" }, null, HttpStatusCode.OK)]
    [InlineData(null, new[] { "viewer" }, HttpStatusCode.OK)]
    [InlineData(new[] { "create:orders" }, null, HttpStatusCode.Forbidden)]
    [InlineData(null, new[] { "guest" }, HttpStatusCode.Forbidden)]
    public async Task Orders_PermissionFromTokenOrFromRole_DecidesAccess(string[]? permissions, string[]? roles, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(permissions: permissions, roles: roles));

        using HttpResponseMessage response = await client.GetAsync(new Uri("/api/orders", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Orders_PermissionOnlyInScope_Returns403()
    {
        // The scope claim lists what the application requested; authorization uses the user's permissions.
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(scope: "openid read:orders"));

        using HttpResponseMessage response = await client.GetAsync(new Uri("/api/orders", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("admin", HttpStatusCode.OK)]
    [InlineData("sales", HttpStatusCode.Forbidden)]
    public async Task AdminAudit_WithRole_AllowsOnlyAdmins(string role, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(roles: [role]));

        using HttpResponseMessage response = await client.GetAsync(new Uri("/api/admin/audit", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(Auth0TestTokens.WebClientId, HttpStatusCode.Forbidden)]
    [InlineData(Auth0TestTokens.MobileClientId, HttpStatusCode.NoContent)]
    [InlineData("unknown-client", HttpStatusCode.Forbidden)]
    public async Task MobileDevices_TokenOfEachClient_AllowsOnlyTheMobileApps(string clientId, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(clientId: clientId));

        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/mobile/devices", new { deviceToken = "abc" }, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(Auth0TestTokens.WebClientId, HttpStatusCode.OK)]
    [InlineData(Auth0TestTokens.MobileClientId, HttpStatusCode.Forbidden)]
    public async Task WebDashboard_TokenOfEachClient_AllowsOnlyTheBackendForFrontend(string clientId, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(clientId: clientId, permissions: ["read:dashboard"]));

        using HttpResponseMessage response = await client.GetAsync(new Uri("/api/web/dashboard", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Me_Rfc9068Token_ReadsTheClientFromClientId()
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(clientId: Auth0TestTokens.MobileClientId, rfc9068: true));

        UserProfileResponse? profile = await client.GetFromJsonAsync<UserProfileResponse>("/api/me", TestContext.Current.CancellationToken);

        Assert.Equal("MobileApp", profile!.Client);
    }

    [Theory]
    [InlineData("/api/me", HttpStatusCode.Forbidden)]
    [InlineData("/api/orders", HttpStatusCode.Forbidden)]
    public async Task UserEndpoints_MachineToken_Returns403(string path, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.Machine("sync:orders read:orders"));

        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("sync:orders", HttpStatusCode.Accepted)]
    [InlineData("read:orders", HttpStatusCode.Forbidden)]
    public async Task MachineSync_MachineTokenWithEachScope_AllowsOnlyTheGrantedScope(string scope, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.Machine(scope));

        using HttpResponseMessage response = await client.PostAsync(new Uri("/api/machine/orders/sync", UriKind.Relative), content: null, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task MachineSync_UserTokenWithTheScope_Returns403()
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(scope: "sync:orders", permissions: ["sync:orders"]));

        using HttpResponseMessage response = await client.PostAsync(new Uri("/api/machine/orders/sync", UriKind.Relative), content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/catalog", HttpStatusCode.Unauthorized)]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/health/ready", HttpStatusCode.OK)]
    public async Task FallbackPolicy_AnonymousCaller_IsRejectedUnlessTheEndpointAllowsAnonymous(string path, HttpStatusCode expected)
    {
        using HttpClient client = api.ClientWithToken(token: null);

        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/catalog", "web", HttpStatusCode.OK)]
    [InlineData("/api/catalog", "mobile", HttpStatusCode.OK)]
    [InlineData("/api/catalog", "unknown", HttpStatusCode.Forbidden)]
    [InlineData("/api/catalog", "machine", HttpStatusCode.Forbidden)]
    [InlineData("/api/announcements", "web", HttpStatusCode.OK)]
    [InlineData("/api/announcements", "unknown", HttpStatusCode.Forbidden)]
    [InlineData("/api/announcements", "machine", HttpStatusCode.Forbidden)]
    public async Task FallbackAndDefaultPolicies_TokenOfEachCaller_AcceptOnlyUsersOfConfiguredApps(string path, string caller, HttpStatusCode expected)
    {
        string token = caller switch
        {
            "web" => Auth0TestTokens.User(),
            "mobile" => Auth0TestTokens.User(clientId: Auth0TestTokens.MobileClientId),
            "unknown" => Auth0TestTokens.User(clientId: "unknown-client"),
            _ => Auth0TestTokens.Machine("sync:orders"),
        };
        using HttpClient client = api.ClientWithToken(token);

        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public void Endpoints_AllMapped_OnlyTheProbesAllowAnonymousCallers()
    {
        // The fallback policy protects endpoints without metadata, so the risk is an AllowAnonymous() added by mistake.
        string[] anonymous = [.. api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText ?? string.Empty)
            .Order(StringComparer.Ordinal)];

        Assert.Equal(["/health/live", "/health/ready"], anonymous);
    }

    [Theory]
    [InlineData("""{ "reference": "" }""")]
    [InlineData("""{ "reference": "A-1", "ownerId": "auth0|someone-else" }""")]
    public async Task CreateOrder_InvalidBody_Returns400(string body)
    {
        // Claims say who the caller is; the body is still request input (an empty value, or a member the API does not read).
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(permissions: ["create:orders"]));
        using StringContent content = new(body, System.Text.Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.PostAsync(new Uri("/api/orders", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed record UserProfileResponse(string Id, string? Client, string[] Roles, string[] Permissions, string? Email);
}
