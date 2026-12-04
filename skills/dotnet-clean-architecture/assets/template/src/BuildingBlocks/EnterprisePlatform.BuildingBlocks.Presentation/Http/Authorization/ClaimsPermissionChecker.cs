using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;
using Microsoft.Extensions.Options;

namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Authorization;

/// <summary>
/// Reads the caller's permissions from the validated token. Anonymous callers hold none (fail closed).
/// </summary>
/// <param name="httpContextAccessor">The accessor of the current request.</param>
/// <param name="options">The permission claim type.</param>
public sealed class ClaimsPermissionChecker(IHttpContextAccessor httpContextAccessor, IOptions<PermissionOptions> options) : IPermissionChecker
{
    /// <inheritdoc />
    public Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken = default)
    {
        System.Security.Claims.ClaimsPrincipal? user = httpContextAccessor.HttpContext?.User;
        bool granted = user?.Identity?.IsAuthenticated == true
            && user.HasClaim(claim => claim.Type == options.Value.PermissionClaimType && string.Equals(claim.Value, permission, StringComparison.Ordinal));
        return Task.FromResult(granted);
    }
}
