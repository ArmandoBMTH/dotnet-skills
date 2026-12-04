using System.Reflection;

namespace EnterprisePlatform.Architecture.Tests;

/// <summary>
/// What a module exposes: handlers, endpoints and event handlers stay internal, so other code reaches a module only through
/// its contracts and the dispatcher.
/// </summary>
public sealed class ModuleBoundaryTests
{
    private static readonly string[] s_internalContracts =
    [
        "ICommandHandler`2", "IQueryHandler`2", "IEventHandler`1", "IDomainEventHandler`1", "IEndpoint",
    ];

    [Fact]
    public void ModuleTypes_ImplementingHandlersOrEndpoints_AreNotPublic()
    {
        string[] violations = [.. Solution.Modules()
            .SelectMany(component => component.Assembly.DefinedTypes)
            .Where(type => type.IsVisible && type.ImplementedInterfaces.Any(contract => s_internalContracts.Contains(contract.Name)))
            .Select(type => type.FullName!)];

        Assert.Empty(violations);
    }

    [Fact]
    public void Contracts_PublicTypes_AreInterfacesEnumsOrImmutableRecords()
    {
        string[] violations = [.. Solution.Modules("Contracts")
            .SelectMany(component => component.Assembly.ExportedTypes)
            .Where(type => !type.IsInterface && !type.IsEnum && (!IsRecord(type) || HasPublicSetter(type)))
            .Select(type => type.FullName!)];

        Assert.Empty(violations);
    }

    [Fact]
    public void IntegrationEvents_InContracts_AreDeclaredInAVersionNamespace()
    {
        string[] violations = [.. Solution.Modules("Contracts")
            .SelectMany(component => component.Assembly.ExportedTypes)
            .Where(type => type.GetInterfaces().Any(contract => contract.Name == "IIntegrationEvent"))
            .Where(type => type.Namespace is null || !type.Namespace.Contains(".IntegrationEvents.V", StringComparison.Ordinal))
            .Select(type => type.FullName!)];

        Assert.Empty(violations);
    }

    [Fact]
    public void CommandsAndQueries_InApplication_AreImmutableRecordsThatDeclareAPermission()
    {
        // The authorization behavior fails closed at run time; this finds a missing permission before that.
        string[] violations = [.. Solution.Modules("Application")
            .SelectMany(component => component.Assembly.DefinedTypes)
            .Where(type => type.ImplementedInterfaces.Any(contract => contract.IsGenericType && contract.Name is "ICommand`1" or "IQuery`1"))
            .Where(type => !type.IsSealed || !IsRecord(type) || !type.ImplementedInterfaces.Any(contract => contract.Name == "ISecuredRequest"))
            .Select(type => type.FullName!)];

        Assert.Empty(violations);
    }

    // A public "set" accessor (not "init") lets consumers change a contract value after it was created.
    private static bool HasPublicSetter(Type type) => type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Any(property => property.SetMethod is { IsPublic: true } setter
            && !setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)));

    // The compiler gives records a protected EqualityContract property; the shape of compiled types is what this test checks.
    private static bool IsRecord(Type type) =>
        // audit-tests: ignore TS010 (architecture rule on the compiled shape, not a test of behavior through private members).
        type.GetProperty("EqualityContract", BindingFlags.Instance | BindingFlags.NonPublic) is not null;
}
