namespace EnterprisePlatform.Modules.ModuleTemplate.Application.Permissions;

/// <summary>
/// The permissions of this module, declared by its commands and queries (<c>ISecuredRequest</c>) and granted by the
/// identity provider. Format: <c>{action}:{module}</c>, as Auth0 RBAC names permissions (<c>dotnet-auth0</c>).
/// </summary>
public static class ModuleTemplatePermissions
{
    /// <summary>
    /// Read this module's data.
    /// </summary>
    public const string Read = "read:module-template";

    /// <summary>
    /// Change this module's data.
    /// </summary>
    public const string Write = "write:module-template";
}
