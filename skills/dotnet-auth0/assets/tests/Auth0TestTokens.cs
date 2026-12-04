using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MyApp.Identity.Tests;

/// <summary>
/// Issues access tokens shaped like Auth0's (issuer, audience, azp or client_id, permissions, namespaced claims), signed
/// with a local RSA key, so authorization is tested without calling Auth0.
/// </summary>
public static class Auth0TestTokens
{
    public const string Domain = "tenant.example.auth0.com";
    public const string Issuer = "https://tenant.example.auth0.com/";
    public const string Audience = "https://api.example.com";
    public const string Namespace = "https://myapp.example.com/";
    public const string WebClientId = "web-bff-client";
    public const string MobileClientId = "ios-app-client";
    public const string MachineClientId = "sync-service-client";

    public static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "test-key" };

    private static readonly string[] s_attackerPermissions = ["read:orders"];

    private static readonly RsaSecurityKey s_otherKey = new(RSA.Create(2048)) { KeyId = "test-key" };

    private static readonly ECDsaSecurityKey s_dpopKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

    // The real clock on purpose: the API validates token lifetimes and DPoP proof times against the current time.
    // audit-tests: ignore TS005.
    private static DateTime Now => DateTime.UtcNow;

    /// <summary>
    /// Creates a user access token.
    /// </summary>
    public static string User(
        string clientId = WebClientId,
        string[]? permissions = null,
        string[]? roles = null,
        string? scope = null,
        bool rfc9068 = false,
        string audience = Audience,
        TimeSpan? expiresIn = null,
        RsaSecurityKey? key = null,
        IDictionary<string, object>? extraClaims = null)
    {
        Dictionary<string, object> claims = new()
        {
            ["sub"] = "auth0|6553da60a54af58e29493993",
            [rfc9068 ? "client_id" : "azp"] = clientId,
            ["scope"] = scope ?? "openid profile email",
            [Namespace + "email"] = "user@example.com",
        };
        if (permissions is not null)
        {
            claims["permissions"] = permissions;
        }

        if (roles is not null)
        {
            claims[Namespace + "roles"] = roles;
        }

        foreach ((string name, object value) in extraClaims ?? new Dictionary<string, object>())
        {
            claims[name] = value;
        }

        return Create(claims, audience, expiresIn, key ?? SigningKey, rfc9068 ? "at+jwt" : "JWT");
    }

    /// <summary>
    /// Creates a machine-to-machine access token (Client Credentials).
    /// </summary>
    public static string Machine(string scope, string clientId = MachineClientId) => Create(
        new Dictionary<string, object>
        {
            ["sub"] = clientId + "@clients",
            ["azp"] = clientId,
            ["gty"] = "client-credentials",
            ["scope"] = scope,
        },
        Audience,
        expiresIn: null,
        SigningKey,
        "JWT");

    /// <summary>
    /// Creates an ID token, which is issued for the client application, not for the API.
    /// </summary>
    public static string IdToken() => Create(
        new Dictionary<string, object> { ["sub"] = "auth0|6553da60a54af58e29493993", ["email"] = "user@example.com" },
        WebClientId,
        expiresIn: null,
        SigningKey,
        "JWT");

    /// <summary>
    /// Creates a user access token bound to the test DPoP key (<c>cnf.jkt</c>), as Auth0 issues it to an app that uses DPoP.
    /// </summary>
    public static string DPoPBoundUser(string clientId = MobileClientId) => User(
        clientId,
        extraClaims: new Dictionary<string, object>
        {
            ["cnf"] = new Dictionary<string, object> { ["jkt"] = Base64UrlEncoder.Encode(PublicJwk(s_dpopKey).ComputeJwkThumbprint()) },
        });

    /// <summary>
    /// Creates a DPoP proof (RFC 9449) for one request, signed with the test DPoP key or another one.
    /// </summary>
    public static string DPoPProof(HttpMethod method, Uri url, string accessToken, bool withAnotherKey = false)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(url);
        ECDsaSecurityKey key = withAnotherKey ? new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)) : s_dpopKey;
        JsonWebKey jwk = PublicJwk(key);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = "dpop+jwt",
            AdditionalHeaderClaims = new Dictionary<string, object>
            {
                ["jwk"] = new Dictionary<string, object> { ["kty"] = jwk.Kty, ["crv"] = jwk.Crv, ["x"] = jwk.X, ["y"] = jwk.Y },
            },
            Claims = new Dictionary<string, object>
            {
                ["jti"] = Guid.NewGuid().ToString("N"),
                ["htm"] = method.Method,
                ["htu"] = url.GetLeftPart(UriPartial.Path),
                ["iat"] = new DateTimeOffset(Now).ToUnixTimeSeconds(),
                ["ath"] = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(accessToken))),
            },
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.EcdsaSha256),
        });
    }

    /// <summary>
    /// Creates a token signed with another key that has the same key identifier.
    /// </summary>
    public static string SignedWithAnotherKey() => User(key: s_otherKey);

    /// <summary>
    /// Creates a token signed with a shared secret (HS256) instead of the tenant's RSA key.
    /// </summary>
    public static string SymmetricallySigned()
    {
        SymmetricSecurityKey secret = new(RandomNumberGenerator.GetBytes(32));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Claims = new Dictionary<string, object> { ["sub"] = "auth0|attacker", ["azp"] = WebClientId, ["permissions"] = s_attackerPermissions },
            Expires = Now.AddMinutes(10),
            SigningCredentials = new SigningCredentials(secret, SecurityAlgorithms.HmacSha256),
        });
    }

    private static JsonWebKey PublicJwk(ECDsaSecurityKey key)
    {
        JsonWebKey jwk = JsonWebKeyConverter.ConvertFromECDsaSecurityKey(key);
        return new JsonWebKey { Kty = jwk.Kty, Crv = jwk.Crv, X = jwk.X, Y = jwk.Y };
    }

    private static string Create(Dictionary<string, object> claims, string audience, TimeSpan? expiresIn, RsaSecurityKey key, string type)
    {
        DateTime now = Now;
        TimeSpan lifetime = expiresIn ?? TimeSpan.FromMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = lifetime < TimeSpan.Zero ? now.Add(lifetime).AddMinutes(-10) : now,
            NotBefore = lifetime < TimeSpan.Zero ? now.Add(lifetime).AddMinutes(-10) : now,
            Expires = now.Add(lifetime),
            TokenType = type,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
        });
    }
}
