using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Testing.Web;

/// <summary>Registers <see cref="TestAuthHandler"/> and attaches test users to clients.</summary>
public static class TestAuthentication
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the test scheme and makes it the default for authenticate, challenge and forbid, replacing
        /// the application's scheme (JWT bearer, cookies) in tests.
        /// </summary>
        /// <remarks>
        /// Policies that name their schemes explicitly (<c>policy.AuthenticationSchemes</c>) keep using those
        /// schemes; add the test scheme to them in the test services.
        /// </remarks>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddTestAuthentication()
        {
            services.AddAuthentication()
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = TestAuthHandler.SchemeName;
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultForbidScheme = TestAuthHandler.SchemeName;
            });
            return services;
        }
    }

    /// <summary>Gets the headers that authenticate a browser or another HTTP client as the given user.</summary>
    /// <param name="user">The user.</param>
    /// <returns>Header names and values.</returns>
    public static IReadOnlyDictionary<string, string> HeadersFor(TestUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase) { [TestAuthHandler.UserHeader] = user.Id };
        if (user.Roles.Count > 0)
        {
            headers[TestAuthHandler.RolesHeader] = string.Join(',', user.Roles);
        }

        return headers;
    }
}
