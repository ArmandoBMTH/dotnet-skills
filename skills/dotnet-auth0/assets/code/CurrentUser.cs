using System.Security.Claims;
using Microsoft.Extensions.Options;

namespace MyApp.Identity;

/// <summary>
/// The caller of a request, read from a validated Auth0 access token: who the user is, which application called, and what
/// the user may do. Bind it as an endpoint parameter (<c>(CurrentUser user) =&gt; …</c>).
/// </summary>
public sealed class CurrentUser
{
    private readonly ClaimsPrincipal _principal;
    private readonly Auth0AuthorizationOptions _options;

    private CurrentUser(ClaimsPrincipal principal, Auth0AuthorizationOptions options)
    {
        _principal = principal;
        _options = options;
        Id = principal.FindFirstValue(Auth0ClaimTypes.Subject) ?? string.Empty;
        ClientId = principal.FindFirstValue(Auth0ClaimTypes.AuthorizedParty) ?? principal.FindFirstValue(Auth0ClaimTypes.ClientId);
        ClientKind = ClientId is not null && options.Clients.TryGetValue(ClientId, out ApiClientKind kind) ? kind : null;
        IsMachine = principal.FindFirstValue(Auth0ClaimTypes.GrantType) == Auth0ClaimTypes.ClientCredentialsGrant
            || Id.EndsWith("@clients", StringComparison.Ordinal);
        Roles = principal.FindAll(options.RolesClaim).Select(claim => claim.Value).ToHashSet(StringComparer.Ordinal);
        Permissions = EffectivePermissions(principal, options, Roles);
        Scopes = (principal.FindFirstValue(Auth0ClaimTypes.Scope) ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);
        OrganizationId = principal.FindFirstValue(Auth0ClaimTypes.OrganizationId);
    }

    /// <summary>
    /// Gets the Auth0 user identifier (<c>sub</c>), for example <c>auth0|6553da60a54af58e29493993</c>. Use it as the key of
    /// the user in your database.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the Auth0 client identifier of the calling application (<c>azp</c>, or <c>client_id</c> in RFC 9068 tokens).
    /// </summary>
    public string? ClientId { get; }

    /// <summary>
    /// Gets the kind of the calling application, or <see langword="null"/> when its client identifier is not configured.
    /// </summary>
    public ApiClientKind? ClientKind { get; }

    /// <summary>
    /// Gets a value indicating whether the token belongs to a machine (Client Credentials) instead of a user.
    /// </summary>
    public bool IsMachine { get; }

    /// <summary>
    /// Gets the user's roles from the namespaced roles claim.
    /// </summary>
    public IReadOnlySet<string> Roles { get; }

    /// <summary>
    /// Gets the user's effective permissions: the <c>permissions</c> claim plus those granted by roles in
    /// <see cref="Auth0AuthorizationOptions.RolePermissions"/>.
    /// </summary>
    public IReadOnlySet<string> Permissions { get; }

    /// <summary>
    /// Gets the scopes granted to the calling application. With RBAC they are the intersection of what the application
    /// requested and what the user may do; authorize with <see cref="Permissions"/>.
    /// </summary>
    public IReadOnlySet<string> Scopes { get; }

    /// <summary>
    /// Gets the Auth0 Organization identifier, when the user signed in through one.
    /// </summary>
    public string? OrganizationId { get; }

    /// <summary>
    /// Gets the user's email address from the namespaced <c>email</c> claim, when the post-login Action adds it.
    /// </summary>
    public string? Email => Metadata("email");

    /// <summary>
    /// Gets the user's display name from the namespaced <c>name</c> claim, when the post-login Action adds it.
    /// </summary>
    public string? Name => Metadata("name");

    /// <summary>
    /// Reads the current user from the request. Endpoints that require authorization always have one.
    /// </summary>
    /// <param name="context">The request context.</param>
    /// <returns>The current user, or <see langword="null"/> for an anonymous request.</returns>
    public static ValueTask<CurrentUser?> BindAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult(From(context.User, context.RequestServices.GetRequiredService<IOptions<Auth0AuthorizationOptions>>().Value));
    }

    /// <summary>
    /// Reads the current user from a principal.
    /// </summary>
    /// <param name="principal">The authenticated principal.</param>
    /// <param name="options">The authorization options.</param>
    /// <returns>The current user, or <see langword="null"/> when the principal is not authenticated.</returns>
    public static CurrentUser? From(ClaimsPrincipal principal, Auth0AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(options);
        return principal.Identity?.IsAuthenticated is true ? new CurrentUser(principal, options) : null;
    }

    /// <summary>
    /// Checks one effective permission.
    /// </summary>
    /// <param name="permission">The permission, for example <c>read:orders</c>.</param>
    /// <returns><see langword="true"/> when the user has it.</returns>
    public bool HasPermission(string permission) => Permissions.Contains(permission);

    /// <summary>
    /// Reads a namespaced custom claim added by the post-login Action, for example <c>tenant_id</c>.
    /// </summary>
    /// <param name="name">The claim name without the namespace.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Metadata(string name) => _principal.FindFirstValue(_options.ClaimsNamespace + name);

    internal static HashSet<string> EffectivePermissions(ClaimsPrincipal principal, Auth0AuthorizationOptions options, IEnumerable<string> roles)
    {
        HashSet<string> permissions = new(principal.FindAll(Auth0ClaimTypes.Permissions).Select(claim => claim.Value), StringComparer.Ordinal);
        foreach (string role in roles)
        {
            if (options.RolePermissions.TryGetValue(role, out string[]? granted))
            {
                permissions.UnionWith(granted);
            }
        }

        return permissions;
    }
}
