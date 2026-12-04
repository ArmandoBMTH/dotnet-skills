using System.Globalization;
using EnterprisePlatform.BuildingBlocks.Presentation.Http.Versioning;

namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Routing;

/// <summary>
/// Route groups by version and audience.
/// </summary>
public static class ApiRouteBuilderExtensions
{
    /// <summary>
    /// Returns the group <c>/api/v{version}[/web|/mobile]/{resource}</c>, in the OpenAPI document of that version and
    /// audience and tagged with <paramref name="tag"/>.
    /// </summary>
    /// <param name="app">The route builder.</param>
    /// <param name="version">The major version.</param>
    /// <param name="audience">The audience.</param>
    /// <param name="resource">The resource path, for example <c>orders</c>.</param>
    /// <param name="tag">The OpenAPI tag, usually the module name.</param>
    /// <returns>The group.</returns>
    public static RouteGroupBuilder MapApiGroup(this IEndpointRouteBuilder app, int version, ApiAudience audience, string resource, string tag)
    {
        string audienceSegment = audience == ApiAudience.Shared ? string.Empty : "/" + audience.ToString().ToLowerInvariant();
        string prefix = string.Create(CultureInfo.InvariantCulture, $"/api/v{version}{audienceSegment}/{resource}");
        return app.MapGroup(prefix)
            .WithGroupName(ApiDocuments.Name(version, audience))
            .WithTags(tag);
    }
}
