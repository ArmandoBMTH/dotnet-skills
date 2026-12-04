using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore.Design;

namespace EnterprisePlatform.Modules.ModuleTemplate.Infrastructure.Persistence;

/// <summary>
/// Creates the context for the EF Core tools (<c>dotnet ef migrations add Name --project ...Infrastructure
/// --startup-project src/Host/...</c>), with the same provider options as the application. Adding and scripting
/// migrations do not connect; <c>database update</c> and bundles receive the connection with <c>--connection</c>.
/// </summary>
internal sealed class ModuleTemplateDbContextFactory : IDesignTimeDbContextFactory<ModuleTemplateDbContext>
{
    /// <inheritdoc />
    public ModuleTemplateDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ModuleTemplateDbContext>()
        .UseNpgsql(npgsql => ModuleServiceCollectionExtensions.ConfigureNpgsql(npgsql, Schemas.ModuleTemplate))
        .UseSnakeCaseNamingConvention()
        .Options);
}
