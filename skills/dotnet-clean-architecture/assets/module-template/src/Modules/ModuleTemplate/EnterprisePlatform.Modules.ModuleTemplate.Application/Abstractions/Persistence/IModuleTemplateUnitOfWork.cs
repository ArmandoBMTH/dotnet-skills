using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;

namespace EnterprisePlatform.Modules.ModuleTemplate.Application.Abstractions.Persistence;

/// <summary>
/// The unit of work of this module's schema. Handlers of this module depend on it, never on another module's.
/// </summary>
public interface IModuleTemplateUnitOfWork : IUnitOfWork;
