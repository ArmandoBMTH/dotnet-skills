using System.Security.Claims;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;

namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Authorization;

/// <summary>
/// The caller of the current HTTP request, from the validated token. Claims keep their token names (<c>sub</c>), as the
/// JWT setup of <c>dotnet-owasp-security</c> configures (<c>MapInboundClaims = false</c>).
/// </summary>
/// <param name="httpContextAccessor">The accessor of the current request.</param>
public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    /// <inheritdoc />
    public bool IsAuthenticated => httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    /// <inheritdoc />
    public string? Id => IsAuthenticated ? httpContextAccessor.HttpContext!.User.FindFirstValue("sub") : null;
}
