namespace MyApp.Identity;

/// <summary>
/// Configures how the API reads users, roles, permissions and client applications from Auth0 access tokens. Bound from
/// <c>Auth0:Authorization</c>.
/// </summary>
public sealed class Auth0AuthorizationOptions
{
    /// <summary>
    /// The configuration section bound by <c>AddAuth0Api</c>, relative to the Auth0 section.
    /// </summary>
    public const string SectionName = "Authorization";

    /// <summary>
    /// Gets or sets the namespace of the custom claims added by the post-login Action, ending with <c>/</c>, for example
    /// <c>https://myapp.example.com/</c>. Auth0 does not allow non-namespaced private claims in access tokens for an API.
    /// </summary>
    public string ClaimsNamespace { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name, inside <see cref="ClaimsNamespace"/>, of the claim that carries the user's roles. The default
    /// is <c>roles</c> (the full claim is, for example, <c>https://myapp.example.com/roles</c>); a plain <c>roles</c> claim
    /// is reserved by Auth0.
    /// </summary>
    public string RolesClaimName { get; set; } = "roles";

    /// <summary>
    /// Gets the client applications allowed to call the API, by Auth0 client identifier. A token from a client that is not
    /// listed has no <see cref="ApiClientKind"/> and fails every client requirement.
    /// </summary>
    public IDictionary<string, ApiClientKind> Clients { get; } = new Dictionary<string, ApiClientKind>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the permissions granted by each role, while Auth0 does not yet put permissions in the token. Endpoints require
    /// permissions from the start; this map makes roles satisfy them until RBAC permissions are enabled, and is then
    /// emptied without touching any endpoint.
    /// </summary>
    public IDictionary<string, string[]> RolePermissions { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the full name of the roles claim.
    /// </summary>
    public string RolesClaim => ClaimsNamespace + RolesClaimName;
}
