using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace MyApp.Identity.Authorization;

/// <summary>
/// Requires one permission, for example <c>read:orders</c>. Several requirements on one endpoint are all required.
/// </summary>
/// <param name="Permission">The required permission.</param>
public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

/// <summary>
/// Satisfies <see cref="PermissionRequirement"/> from the <c>permissions</c> claim of the access token, or from the
/// user's roles through <see cref="Auth0AuthorizationOptions.RolePermissions"/>. The <c>scope</c> claim is not used.
/// </summary>
/// <param name="options">The authorization options.</param>
public sealed class PermissionAuthorizationHandler(IOptions<Auth0AuthorizationOptions> options) : AuthorizationHandler<PermissionRequirement>
{
    /// <inheritdoc />
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (CurrentUser.From(context.User, options.Value) is { IsMachine: false } user && user.HasPermission(requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
