namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Abstractions;

/// <summary>
/// One HTTP endpoint of a module, in its own folder with its request and response
/// (<c>Http/Endpoints/V1/Web/Orders/CreateOrder/CreateOrderEndpoint.cs</c>). Implementations are internal, sealed and
/// stateless with a parameterless constructor; the module maps them all with <c>MapEndpointsOf</c>.
/// </summary>
public interface IEndpoint
{
    /// <summary>
    /// Maps the endpoint, usually on <c>app.MapApiGroup(...)</c>.
    /// </summary>
    /// <param name="app">The route builder.</param>
    void MapEndpoint(IEndpointRouteBuilder app);
}
