namespace EnterprisePlatform.BuildingBlocks.Presentation.Http.Versioning;

/// <summary>
/// The client an endpoint is designed for. Each audience has its own route segment, OpenAPI document and authorization
/// policy, so a change for one client cannot break another.
/// </summary>
public enum ApiAudience
{
    /// <summary>
    /// Used by every client: <c>/api/v1/{resource}</c>.
    /// </summary>
    Shared,

    /// <summary>
    /// Used by the web front end (or its backend for frontend): <c>/api/v1/web/{resource}</c>.
    /// </summary>
    Web,

    /// <summary>
    /// Used by the mobile apps: <c>/api/v1/mobile/{resource}</c>.
    /// </summary>
    Mobile,
}
