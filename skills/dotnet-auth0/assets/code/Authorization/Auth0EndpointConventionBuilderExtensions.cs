namespace MyApp.Identity.Authorization;

/// <summary>
/// Endpoint conventions that state what a caller must have: permissions, roles or the kind of client application.
/// </summary>
public static class Auth0EndpointConventionBuilderExtensions
{
    extension<TBuilder>(TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        /// <summary>
        /// Requires every given permission (from the token's <c>permissions</c> claim, or granted by a role while roles are
        /// mapped to permissions), from a configured user application. Machine tokens never satisfy a permission.
        /// </summary>
        /// <param name="permissions">The permissions, for example <c>read:orders</c>.</param>
        /// <returns>The same builder, for chaining.</returns>
        public TBuilder RequirePermission(params string[] permissions)
        {
            ArgumentNullException.ThrowIfNull(permissions);
            ArgumentOutOfRangeException.ThrowIfZero(permissions.Length, nameof(permissions));
            return builder.RequireAuthorization(policy =>
            {
                policy.RequireAuthenticatedUser().AddRequirements(ClientKindRequirement.AnyUserClient);
                foreach (string permission in permissions)
                {
                    policy.AddRequirements(new PermissionRequirement(permission));
                }
            });
        }

        /// <summary>
        /// Requires one of the given roles, from the namespaced roles claim, from a configured user application. Prefer
        /// permissions for new endpoints: roles change meaning as an application grows, permissions do not.
        /// </summary>
        /// <param name="roles">The accepted roles.</param>
        /// <returns>The same builder, for chaining.</returns>
        public TBuilder RequireAnyRole(params string[] roles)
        {
            ArgumentNullException.ThrowIfNull(roles);
            ArgumentOutOfRangeException.ThrowIfZero(roles.Length, nameof(roles));
            return builder.RequireAuthorization(policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(ClientKindRequirement.AnyUserClient)
                .RequireRole(roles));
        }

        /// <summary>
        /// Requires a machine-to-machine token (Client Credentials) from a configured machine client, with every given scope.
        /// </summary>
        /// <param name="scopes">The scopes granted to the machine client, for example <c>sync:orders</c>.</param>
        /// <returns>The same builder, for chaining.</returns>
        public TBuilder RequireMachineScope(params string[] scopes)
        {
            ArgumentNullException.ThrowIfNull(scopes);
            ArgumentOutOfRangeException.ThrowIfZero(scopes.Length, nameof(scopes));
            return builder.RequireAuthorization(policy =>
            {
                policy.RequireAuthenticatedUser();
                foreach (string scope in scopes)
                {
                    policy.AddRequirements(new MachineScopeRequirement(scope));
                }
            });
        }

        /// <summary>
        /// Requires the token to come from one of the given kinds of client application, for example only the web
        /// backend for frontend, or only the mobile apps.
        /// </summary>
        /// <param name="kinds">The accepted kinds.</param>
        /// <returns>The same builder, for chaining.</returns>
        public TBuilder RequireClient(params ApiClientKind[] kinds)
        {
            ArgumentNullException.ThrowIfNull(kinds);
            ArgumentOutOfRangeException.ThrowIfZero(kinds.Length, nameof(kinds));
            return builder.RequireAuthorization(policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new ClientKindRequirement(kinds.ToHashSet())));
        }
    }
}
