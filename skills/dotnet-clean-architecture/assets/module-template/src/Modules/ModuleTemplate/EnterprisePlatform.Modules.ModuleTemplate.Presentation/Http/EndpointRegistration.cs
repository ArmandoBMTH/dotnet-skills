namespace EnterprisePlatform.Modules.ModuleTemplate.Presentation.Http;

/// <summary>
/// Maps this module's HTTP endpoints.
/// </summary>
public static class EndpointRegistration
{
    /// <summary>
    /// Maps every <see cref="IEndpoint"/> of this assembly (<c>Http/Endpoints/V{n}/{Shared|Web|Mobile}/...</c>).
    /// </summary>
    /// <param name="app">The route builder.</param>
    /// <returns>The same route builder.</returns>
    public static IEndpointRouteBuilder MapModuleTemplateEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpointsOf(typeof(EndpointRegistration).Assembly);
}
