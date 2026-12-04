using System.Globalization;

namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Versioning;

/// <summary>
/// The OpenAPI document of each version and audience: <c>v1-shared</c>, <c>v1-web</c>, <c>v1-mobile</c>. The build exports
/// them to <c>contracts/openapi/v1/shared.json</c>, <c>web.json</c> and <c>mobile.json</c>, where changes are reviewed.
/// </summary>
public static class ApiDocuments
{
    /// <summary>
    /// The major versions this host serves. Add a version only for a breaking change, and keep the previous one until its
    /// clients moved.
    /// </summary>
    public static readonly IReadOnlyList<int> Versions = [1];

    /// <summary>
    /// Returns the document name of a version and audience.
    /// </summary>
    /// <param name="version">The major version.</param>
    /// <param name="audience">The audience.</param>
    /// <returns>The document name, for example <c>v1-web</c>.</returns>
    public static string Name(int version, ApiAudience audience) =>
        string.Create(CultureInfo.InvariantCulture, $"v{version}-{audience.ToString().ToLowerInvariant()}");

    /// <summary>
    /// Returns every document name.
    /// </summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> All() =>
        Versions.SelectMany(version => Enum.GetValues<ApiAudience>().Select(audience => Name(version, audience)));
}
