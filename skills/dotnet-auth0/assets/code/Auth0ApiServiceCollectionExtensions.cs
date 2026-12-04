using Auth0.AspNetCore.Authentication.Api;
using Auth0.AspNetCore.Authentication.Api.DPoP;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MyApp.Identity.Authorization;

namespace MyApp.Identity;

/// <summary>
/// Registers Auth0 access token validation and the authorization rules of an API.
/// </summary>
public static class Auth0ApiServiceCollectionExtensions
{
    /// <summary>
    /// The authentication scheme registered by the Auth0 SDK.
    /// </summary>
    public const string AuthenticationScheme = "Auth0";

    private static readonly string[] s_signingAlgorithms = ["RS256"];

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Validates Auth0 access tokens for one API (domain and audience from <paramref name="auth0Section"/>), reads users,
        /// roles, permissions and client applications as configured in its <c>Authorization</c> subsection, and requires an
        /// authenticated user of a configured user application on every endpoint that does not opt out with
        /// <c>AllowAnonymous()</c> or state its own requirement.
        /// </summary>
        /// <remarks>
        /// On top of the SDK's defaults, token validation keeps the claim names of the token (no inbound mapping), accepts
        /// only RS256 signatures, reduces the clock skew to 30 seconds, and uses <c>sub</c> as the name and the namespaced
        /// roles claim as the role claim. The authorization options are validated when the application starts. The same
        /// policy is the fallback policy (endpoints without authorization metadata) and the default policy (a plain
        /// <c>RequireAuthorization()</c> or <c>[Authorize]</c>), so neither lets machines or unconfigured clients in; machine
        /// endpoints say <c>RequireClient(ApiClientKind.MachineToMachine)</c> and <c>RequireMachineScope(...)</c>. Call it
        /// after any other code that sets the fallback or default policy: the last registration wins.
        /// </remarks>
        /// <param name="auth0Section">The <c>Auth0</c> configuration section (<c>Domain</c>, <c>Audience</c>, <c>Authorization</c>).</param>
        /// <param name="configureDPoP">
        /// Enables DPoP-bound tokens (RFC 9449) and configures them, for example
        /// <c>dpop =&gt; dpop.Mode = DPoPModes.Allowed</c>; <see langword="null"/> accepts bearer tokens only.
        /// </param>
        /// <returns>The same service collection, for chaining.</returns>
        public IServiceCollection AddAuth0Api(IConfigurationSection auth0Section, Action<DPoPOptions>? configureDPoP = null)
        {
            ArgumentNullException.ThrowIfNull(auth0Section);
            services.AddOptions<Auth0AuthorizationOptions>()
                .Bind(auth0Section.GetSection(Auth0AuthorizationOptions.SectionName))
                .Validate(HasValidNamespace, "Auth0:Authorization:ClaimsNamespace must be an https URL that ends with '/', for example https://myapp.example.com/.")
                .Validate(options => options.Clients.Count > 0, "Auth0:Authorization:Clients must list the Auth0 client identifiers allowed to call the API.")
                .ValidateOnStart();

            Auth0ApiAuthenticationBuilder authentication = services.AddAuth0ApiAuthentication(auth0Section, configureJwtBearer: jwt =>
            {
                // Claims keep their token names: sub, azp, permissions and the namespaced roles claim.
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.NameClaimType = Auth0ClaimTypes.Subject;
                jwt.TokenValidationParameters.ValidAlgorithms = s_signingAlgorithms;
                jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            });
            if (configureDPoP is not null)
            {
                authentication.WithDPoP(configureDPoP);
            }

            // The role claim follows the bound options, so later changes to them reach RequireRole and CurrentUser alike.
            services.AddOptions<JwtBearerOptions>(AuthenticationScheme)
                .PostConfigure<IOptions<Auth0AuthorizationOptions>>((jwt, authorization) =>
                    jwt.TokenValidationParameters.RoleClaimType = authorization.Value.RolesClaim);

            services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, PermissionAuthorizationHandler>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, ClientKindAuthorizationHandler>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, MachineScopeAuthorizationHandler>());
            AuthorizationPolicy userOfKnownClient = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(ClientKindRequirement.AnyUserClient)
                .Build();
            services.AddAuthorizationBuilder()
                .SetDefaultPolicy(userOfKnownClient)
                .SetFallbackPolicy(userOfKnownClient);
            return services;
        }
    }

    // A roles claim without a namespace would be dropped by Auth0 ("roles" is a restricted claim).
    private static bool HasValidNamespace(Auth0AuthorizationOptions options) =>
        Uri.TryCreate(options.ClaimsNamespace, UriKind.Absolute, out Uri? ns)
        && ns.Scheme == Uri.UriSchemeHttps
        && options.ClaimsNamespace.EndsWith('/');
}
