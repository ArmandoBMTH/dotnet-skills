using EnterprisePlatform.Modules.Orders.Presentation.FunctionalTests;
using EnterprisePlatform.Testing.TestContainers;

[assembly: AssemblyFixture(typeof(PlatformDatabase))]

namespace EnterprisePlatform.Modules.Orders.Presentation.FunctionalTests;

/// <summary>
/// One PostgreSQL container for every test of this project, with each module's tables in its schema.
/// </summary>
public sealed class PlatformDatabase : PlatformDatabaseFixture<Program>;
