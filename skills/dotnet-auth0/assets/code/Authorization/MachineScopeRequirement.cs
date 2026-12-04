using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace MyApp.Identity.Authorization;

/// <summary>
/// Requires a machine-to-machine token whose granted scopes include the given scope. Machines have no user and therefore
/// no roles or user permissions: what the client was granted in Auth0 is its authorization.
/// </summary>
/// <param name="Scope">The required scope, for example <c>sync:orders</c>.</param>
public sealed record MachineScopeRequirement(string Scope) : IAuthorizationRequirement;

/// <summary>
/// Satisfies <see cref="MachineScopeRequirement"/> for machine tokens from a client configured as
/// <see cref="ApiClientKind.MachineToMachine"/> whose <c>scope</c> claim contains the scope.
/// </summary>
/// <param name="options">The authorization options.</param>
public sealed class MachineScopeAuthorizationHandler(IOptions<Auth0AuthorizationOptions> options) : AuthorizationHandler<MachineScopeRequirement>
{
    /// <inheritdoc />
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MachineScopeRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (CurrentUser.From(context.User, options.Value) is { IsMachine: true, ClientKind: ApiClientKind.MachineToMachine } machine
            && machine.Scopes.Contains(requirement.Scope))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
