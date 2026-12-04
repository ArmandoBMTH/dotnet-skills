using System.Net;
using System.Net.Http.Headers;

namespace MyApp.Identity.Tests;

/// <summary>
/// DPoP-bound tokens (RFC 9449) as the iOS and Android SDKs send them, with the sample in <c>DPoPModes.Allowed</c>.
/// </summary>
public sealed class DPoPTests(DPoPAllowedApiFactory api) : IClassFixture<DPoPAllowedApiFactory>
{
    private static readonly Uri s_me = new("http://localhost/api/me");

    [Fact]
    public async Task Me_BoundTokenWithProof_Returns200()
    {
        string token = Auth0TestTokens.DPoPBoundUser();
        using HttpResponseMessage response = await SendAsync(token, Auth0TestTokens.DPoPProof(HttpMethod.Get, s_me, token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Me_BoundTokenSentAsBearer_Returns401()
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.DPoPBoundUser());

        using HttpResponseMessage response = await client.GetAsync(s_me, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_ProofSignedByAnotherKey_Returns401()
    {
        string token = Auth0TestTokens.DPoPBoundUser();
        using HttpResponseMessage response = await SendAsync(token, Auth0TestTokens.DPoPProof(HttpMethod.Get, s_me, token, withAnotherKey: true));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_ProofForAnotherRequest_Returns400InvalidDPoPProof()
    {
        string token = Auth0TestTokens.DPoPBoundUser();
        using HttpResponseMessage response = await SendAsync(token, Auth0TestTokens.DPoPProof(HttpMethod.Post, s_me, token));

        // SDK 1.0.2 answers an invalid proof with 400 and error="invalid_dpop_proof".
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "DPoP" && header.Parameter!.Contains("invalid_dpop_proof", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Me_NoTokenWithDPoPEnabled_Returns400InsteadOf401()
    {
        using HttpClient client = api.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(s_me, TestContext.Current.CancellationToken);

        // SDK 1.0.2 behavior that clients must handle (bearer-only mode answers 401): see references/token-validation.md.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Me_BearerTokenWithoutBinding_Returns200()
    {
        using HttpClient client = api.ClientWithToken(Auth0TestTokens.User(clientId: Auth0TestTokens.MobileClientId));

        using HttpResponseMessage response = await client.GetAsync(s_me, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(string token, string proof)
    {
        using HttpClient client = api.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, s_me);
        request.Headers.Authorization = new AuthenticationHeaderValue("DPoP", token);
        request.Headers.Add("DPoP", proof);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
