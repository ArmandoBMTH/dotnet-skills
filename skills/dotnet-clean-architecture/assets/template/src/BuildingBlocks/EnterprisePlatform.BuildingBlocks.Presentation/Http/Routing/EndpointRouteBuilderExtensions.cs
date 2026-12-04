using System.Reflection;
using EnterprisePlatform.BuildingBlocks.Presentation.Http.Abstractions;

namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Routing;

/// <summary>
/// Maps the <see cref="IEndpoint"/>s of a module's presentation assembly.
/// </summary>
public static class EndpointRouteBuilderExtensions
{
    /// <summary>
    /// Creates and maps every concrete <see cref="IEndpoint"/> declared in <paramref name="assembly"/>.
    /// </summary>
    /// <param name="app">The route builder.</param>
    /// <param name="assembly">The module's presentation assembly.</param>
    /// <returns>The same route builder.</returns>
    public static IEndpointRouteBuilder MapEndpointsOf(this IEndpointRouteBuilder app, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        IEnumerable<Type> endpointTypes = assembly.DefinedTypes
            .Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(IEndpoint)))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
        foreach (Type type in endpointTypes)
        {
            ((IEndpoint)Activator.CreateInstance(type, nonPublic: true)!).MapEndpoint(app);
        }

        return app;
    }
}
