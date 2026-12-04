using EnterprisePlatform.Modules.ModuleTemplate.Contracts.PublicApi;

namespace EnterprisePlatform.Modules.ModuleTemplate.Application.PublicApi;

/// <summary>
/// The in-process implementation of this module's public API, for other modules. Each method dispatches a query through
/// <see cref="IDispatcher"/> (so behaviors apply) and maps the result to <c>Contracts</c> models, never domain types.
/// </summary>
internal sealed class ModuleTemplateApi : IModuleTemplateApi;
