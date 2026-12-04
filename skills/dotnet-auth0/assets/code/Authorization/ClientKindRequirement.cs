using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace MyApp.Identity.Authorization;

/// <summary>
/// Requires the token to come from one of the given kinds of client application, identified by its configured Auth0
/// client identifier.
/// </summary>
/// <param name="Kinds">The accepted kinds.</param>
public sealed record ClientKindRequirement(IReadOnlySet<ApiClientKind> Kinds) : IAuthorizationRequirement
{
    /// <summary>
    /// Gets a requirement that accepts users of every configured user application (every kind except
    /// <see cref="ApiClientKind.MachineToMachine"/>) and refuses machines and clients that are not configured.
    /// </summary>
    public static ClientKindRequirement AnyUserClient { get; } =
        new(Enum.GetValues<ApiClientKind>().Where(kind => kind != ApiClientKind.MachineToMachine).ToHashSet());
}

/// <summary>
/// Satisfies <see cref="ClientKindRequirement"/> when the token's client identifier (<c>azp</c> or <c>client_id</c>) is
/// configured with an accepted kind. Machine tokens only satisfy <see cref="ApiClientKind.MachineToMachine"/>, and user
/// tokens never do.
/// </summary>
/// <param name="options">The authorization options.</param>
public sealed class ClientKindAuthorizationHandler(IOptions<Auth0AuthorizationOptions> options) : AuthorizationHandler<ClientKindRequirement>
{
    /// <inheritdoc />
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ClientKindRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (CurrentUser.From(context.User, options.Value) is { ClientKind: ApiClientKind kind } user
            && requirement.Kinds.Contains(kind)
            && user.IsMachine == (kind == ApiClientKind.MachineToMachine))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
