namespace EnterprisePlatform.Architecture.Tests;

/// <summary>
/// Inner layers stay free of frameworks: the domain and the use cases do not know the database, the web or a broker.
/// </summary>
public sealed class LayerIsolationTests
{
    private static readonly string[] s_infrastructureFrameworks =
        ["Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.Data.SqlClient", "StackExchange.Redis", "RabbitMQ.Client"];

    private static readonly string[] s_webFrameworks = ["Microsoft.AspNetCore", "Grpc.AspNetCore", "ModelContextProtocol"];

    [Fact]
    public void DomainAndSharedKernel_Reference_NoFramework()
    {
        string[] violations = [.. Solution.Components
            .Where(component => component.Kind == "SharedKernel" || component.Layer == "Domain")
            .SelectMany(component => component.ReferencedAssemblyNames()
                .Where(name => !IsBaseLibrary(name) && !name.StartsWith(Solution.Prefix + ".", StringComparison.Ordinal))
                .Select(name => $"{component} -> {name}"))];

        Assert.Empty(violations);
    }

    [Fact]
    public void ApplicationAndContracts_Reference_NoInfrastructureOrWebFramework()
    {
        string[] violations = [.. Solution.Components
            .Where(component => component.Layer is "Application" or "Contracts")
            .SelectMany(component => component.ReferencedAssemblyNames()
                .Where(name => StartsWithAny(name, s_infrastructureFrameworks) || StartsWithAny(name, s_webFrameworks))
                .Select(name => $"{component} -> {name}"))];

        Assert.Empty(violations);
    }

    [Fact]
    public void Presentation_References_NoDataAccessFramework()
    {
        string[] violations = [.. Solution.Components
            .Where(component => component.Layer == "Presentation")
            .SelectMany(component => component.ReferencedAssemblyNames()
                .Where(name => StartsWithAny(name, s_infrastructureFrameworks))
                .Select(name => $"{component} -> {name}"))];

        Assert.Empty(violations);
    }

    private static bool IsBaseLibrary(string name) =>
        name is "System.Runtime" or "System.Collections" or "System.Linq" or "System.Memory" or "netstandard" or "mscorlib"
        || name.StartsWith("System.", StringComparison.Ordinal);

    private static bool StartsWithAny(string name, string[] prefixes) =>
        prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
}
