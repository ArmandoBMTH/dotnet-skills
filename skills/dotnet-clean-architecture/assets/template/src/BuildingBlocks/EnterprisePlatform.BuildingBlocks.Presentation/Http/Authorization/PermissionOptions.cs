namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Authorization;

/// <summary>
/// Where the token carries the caller's permissions.
/// </summary>
public sealed class PermissionOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Authorization";

    /// <summary>
    /// Gets or sets the claim type of each permission. Defaults to <c>permissions</c> (Auth0 RBAC and the
    /// <c>dotnet-auth0</c> skill); a provider that sends roles only can map roles to permissions instead.
    /// </summary>
    public string PermissionClaimType { get; set; } = "permissions";
}
