namespace EnterprisePlatform.Architecture.Tests;

/// <summary>
/// The dependency rule of the onion: each assembly uses only the assemblies its layer allows.
/// </summary>
public sealed class DependencyTests
{
    [Fact]
    public void Solution_EveryProductionAssembly_FollowsTheNamingConvention()
    {
        // Loading classifies every assembly and throws on a name outside the convention.
        Assert.NotEmpty(Solution.Components);
        Assert.Contains(Solution.Components, component => component.Kind == "SharedKernel");
    }

    [Fact]
    public void SharedKernel_References_NoOtherProject()
    {
        Component sharedKernel = Solution.Components.Single(component => component.Kind == "SharedKernel");

        Assert.Empty(sharedKernel.References());
    }

    [Fact]
    public void BuildingBlocks_References_OnlyLowerBuildingBlocksAndTheSharedKernel()
    {
        Dictionary<string, string[]> allowed = new()
        {
            ["Application"] = ["SharedKernel"],
            ["Infrastructure"] = ["SharedKernel", "BuildingBlocks.Application"],
            ["Presentation"] = ["SharedKernel", "BuildingBlocks.Application"],
        };

        string[] violations = [.. Solution.Components
            .Where(component => component.Kind == "BuildingBlocks")
            .SelectMany(component => component.References()
                .Where(reference => !allowed[component.Layer!].Contains(Key(reference)))
                .Select(reference => $"{component} -> {reference}"))];

        Assert.Empty(violations);
    }

    [Fact]
    public void ModuleLayers_References_OnlyWhatTheirLayerAllows()
    {
        string[] violations = [.. Solution.Modules()
            .SelectMany(component => component.References()
                .Where(reference => !IsAllowed(component, reference))
                .Select(reference => $"{component} -> {reference}"))];

        Assert.Empty(violations);
    }

    [Fact]
    public void Host_References_OnlyBuildingBlocksAndModuleCompositionRoots()
    {
        Component host = Solution.Components.Single(component => component.Kind == "Host");

        string[] violations = [.. host.References()
            .Where(reference => reference.Kind == "Module" && reference.Layer != "Module")
            .Select(reference => $"{host} -> {reference}")];

        Assert.Empty(violations);
    }

    private static string Key(Component component) => component.Kind switch
    {
        "SharedKernel" => "SharedKernel",
        "BuildingBlocks" => "BuildingBlocks." + component.Layer,
        _ => component.Kind,
    };

    private static bool IsAllowed(Component from, Component to)
    {
        if (to.Kind == "Module" && to.Module != from.Module)
        {
            // Another module: only its Contracts, and never from the domain.
            return to.Layer == "Contracts" && from.Layer != "Domain" && from.Layer != "Contracts";
        }

        string target = to.Kind == "Module" ? to.Layer! : Key(to);
        string[] allowed = from.Layer switch
        {
            "Domain" => ["SharedKernel"],
            "Contracts" => ["SharedKernel", "BuildingBlocks.Application"],
            "Application" => ["SharedKernel", "BuildingBlocks.Application", "Domain", "Contracts"],
            "Infrastructure" => ["SharedKernel", "BuildingBlocks.Application", "BuildingBlocks.Infrastructure", "Domain", "Application", "Contracts"],
            "Presentation" => ["SharedKernel", "BuildingBlocks.Application", "BuildingBlocks.Presentation", "Application", "Contracts"],
            "Module" => ["SharedKernel", "BuildingBlocks.Application", "BuildingBlocks.Infrastructure", "BuildingBlocks.Presentation", "Domain", "Application", "Infrastructure", "Presentation", "Contracts"],
            _ => [],
        };
        return allowed.Contains(target);
    }
}
