using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace MyApp.Testing.Web;

/// <summary>
/// Authenticates test requests from headers, so integration tests exercise the application's real
/// authorization (policies, roles, resource checks) without an identity provider or signed tokens.
/// </summary>
/// <remarks>
/// Test projects only: never reference it from application code. A request without the user header
/// stays anonymous, so 401 responses remain testable. The claims have the names of the hardened JWT
/// setup of <c>dotnet-owasp-security</c> (<c>MapInboundClaims = false</c>, <c>NameClaimType = "sub"</c>,
/// <c>RoleClaimType = "roles"</c>), so code that reads <c>sub</c>, <c>User.Identity.Name</c> or roles
/// behaves as in production; change the constants if the application maps claims differently.
/// </remarks>
/// <param name="options">Scheme options.</param>
/// <param name="logger">Logger factory.</param>
/// <param name="encoder">URL encoder.</param>
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Name of the authentication scheme.</summary>
    public const string SchemeName = "Test";

    /// <summary>Header with the user identifier.</summary>
    public const string UserHeader = "X-Test-User";

    /// <summary>Header with the comma-separated roles.</summary>
    public const string RolesHeader = "X-Test-Roles";

    /// <summary>Claim with the user identifier, also the identity's name claim.</summary>
    public const string UserIdClaimType = "sub";

    /// <summary>Claim with each role, also the identity's role claim.</summary>
    public const string RoleClaimType = "roles";

    /// <inheritdoc/>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out StringValues userId) || StringValues.IsNullOrEmpty(userId))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        List<Claim> claims = [new(UserIdClaimType, userId.ToString())];
        foreach (string? header in Request.Headers[RolesHeader])
        {
            foreach (string role in (header ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                claims.Add(new Claim(RoleClaimType, role));
            }
        }

        ClaimsPrincipal principal = new(new ClaimsIdentity(claims, SchemeName, UserIdClaimType, RoleClaimType));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
