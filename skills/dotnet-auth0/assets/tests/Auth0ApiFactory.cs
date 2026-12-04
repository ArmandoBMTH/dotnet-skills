using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MyApp.Identity.Tests;

/// <summary>
/// Hosts the sample with the test tenant: the signing keys come from a static configuration instead of Auth0's JWKS
/// endpoint, everything else (issuer, audience, algorithms, lifetime, claims) is validated as in production.
/// </summary>
public class Auth0ApiFactory : WebApplicationFactory<Program>
{
    public HttpClient ClientWithToken(string? token)
    {
        HttpClient client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
        builder.UseSetting("Auth0:Domain", Auth0TestTokens.Domain);
        builder.UseSetting("Auth0:Audience", Auth0TestTokens.Audience);
        builder.UseSetting("Auth0:Authorization:ClaimsNamespace", Auth0TestTokens.Namespace);
        builder.UseSetting("Auth0:Authorization:Clients:" + Auth0TestTokens.WebClientId, "WebBackendForFrontend");
        builder.UseSetting("Auth0:Authorization:Clients:" + Auth0TestTokens.MobileClientId, "MobileApp");
        builder.UseSetting("Auth0:Authorization:Clients:" + Auth0TestTokens.MachineClientId, "MachineToMachine");

        builder.ConfigureTestServices(services => services.PostConfigure<JwtBearerOptions>(Auth0ApiServiceCollectionExtensions.AuthenticationScheme, jwt =>
        {
            OpenIdConnectConfiguration configuration = new() { Issuer = Auth0TestTokens.Issuer };
            configuration.SigningKeys.Add(Auth0TestTokens.SigningKey);
            jwt.Configuration = configuration;
            jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        }));
    }
}

/// <summary>
/// Hosts the sample with DPoP-bound tokens accepted next to bearer tokens (<c>Auth0:DPoP:Mode = Allowed</c>).
/// </summary>
public sealed class DPoPAllowedApiFactory : Auth0ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Auth0:DPoP:Mode", "Allowed");
    }
}

/// <summary>
/// Hosts the sample with a claims namespace that the kit refuses (http instead of https), to test the startup validation.
/// </summary>
public sealed class InvalidNamespaceApiFactory : Auth0ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Auth0:Authorization:ClaimsNamespace", "http://myapp.example.com/");
    }
}
