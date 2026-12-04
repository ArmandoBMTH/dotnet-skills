using EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence;
using EnterprisePlatform.Modules.ModuleTemplate.Application.Abstractions.Persistence;

namespace EnterprisePlatform.Modules.ModuleTemplate.Infrastructure.Persistence;

/// <summary>
/// The unit of work of this module's context.
/// </summary>
/// <param name="db">The context.</param>
/// <param name="services">The request's services.</param>
internal sealed class ModuleTemplateUnitOfWork(ModuleTemplateDbContext db, IServiceProvider services)
    : UnitOfWork<ModuleTemplateDbContext>(db, services), IModuleTemplateUnitOfWork;
