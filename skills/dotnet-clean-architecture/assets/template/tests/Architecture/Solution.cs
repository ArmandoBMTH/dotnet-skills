using System.Reflection;

namespace EnterprisePlatform.Architecture.Tests;

/// <summary>
/// The production assemblies of the solution, classified by the naming convention of the architecture:
/// <c>{Prefix}.SharedKernel</c>, <c>{Prefix}.BuildingBlocks.{Layer}</c>, <c>{Prefix}.Modules.{Module}.{Layer}</c> and
/// <c>{Prefix}.Host</c>.
/// </summary>
internal static class Solution
{
    public const string Prefix = "EnterprisePlatform";

    private static readonly Lazy<IReadOnlyList<Component>> s_components = new(LoadComponents);

    public static IReadOnlyList<Component> Components => s_components.Value;

    public static IEnumerable<Component> Modules(string? layer = null) =>
        Components.Where(component => component.Module is not null && (layer is null || component.Layer == layer));

    private static List<Component> LoadComponents()
    {
        // Every project referenced by this test project is copied next to it.
        List<Component> components = [];
        foreach (string path in Directory.GetFiles(AppContext.BaseDirectory, Prefix + ".*.dll"))
        {
            AssemblyName name = AssemblyName.GetAssemblyName(path);
            if (name.Name!.EndsWith("Tests", StringComparison.Ordinal) || name.Name.StartsWith(Prefix + ".Testing", StringComparison.Ordinal))
            {
                continue;
            }

            // security-scan: ignore SEC028 (closed list: this solution's own assemblies, copied next to the test by its references).
            components.Add(Component.From(Assembly.Load(name)));
        }

        return components;
    }
}

/// <summary>
/// One production assembly and its place in the architecture.
/// </summary>
/// <param name="Assembly">The assembly.</param>
/// <param name="Kind">SharedKernel, BuildingBlocks, Module or Host.</param>
/// <param name="Module">The module name, for module assemblies.</param>
/// <param name="Layer">Domain, Application, Infrastructure, Presentation, Contracts or Module; the building block layer.</param>
internal sealed record Component(Assembly Assembly, string Kind, string? Module, string? Layer)
{
    public string Name => Assembly.GetName().Name!;

    public static Component From(Assembly assembly)
    {
        string[] parts = assembly.GetName().Name![(Solution.Prefix.Length + 1)..].Split('.');
        return parts switch
        {
            ["SharedKernel"] => new(assembly, "SharedKernel", null, null),
            ["BuildingBlocks", string layer] => new(assembly, "BuildingBlocks", null, layer),
            ["Modules", string module, string layer] => new(assembly, "Module", module, layer),
            ["Host"] => new(assembly, "Host", null, null),
            _ => throw new InvalidOperationException($"{assembly.GetName().Name} does not follow the naming convention of the architecture."),
        };
    }

    /// <summary>
    /// Returns the solution assemblies this one uses (the compiler keeps only references the code uses).
    /// </summary>
    public IEnumerable<Component> References() => Assembly.GetReferencedAssemblies()
        .Where(reference => reference.Name!.StartsWith(Solution.Prefix + ".", StringComparison.Ordinal))
        .Select(reference => Solution.Components.Single(component => component.Name == reference.Name));

    /// <summary>
    /// Returns the names of every assembly this one uses, solution or not.
    /// </summary>
    public IEnumerable<string> ReferencedAssemblyNames() => Assembly.GetReferencedAssemblies().Select(reference => reference.Name!);

    public override string ToString() => Name;
}
