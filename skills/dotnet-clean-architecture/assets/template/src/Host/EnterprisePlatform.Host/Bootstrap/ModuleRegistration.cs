using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;

namespace EnterprisePlatform.Host.Bootstrap;

/// <summary>
/// The modules this host runs, in registration order. A module is listed here and referenced through its <c>Module</c>
/// project only.
/// </summary>
internal static class ModuleRegistration
{
    /// <summary>
    /// Gets the modules.
    /// </summary>
    public static IReadOnlyList<IModule> Modules { get; } =
    [
        // modules:begin
        // modules:end
    ];
}
