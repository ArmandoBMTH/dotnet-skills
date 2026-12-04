namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;

/// <summary>
/// The tenant the current request acts for, resolved once by the presentation layer from the validated token (never from
/// a client-supplied header alone). Repositories and readers filter by it, and the database can enforce it with
/// row-level security (<c>dotnet-owasp-security</c>, which uses the same abstraction). Register it only in multi-tenant
/// deployments.
/// </summary>
public interface ITenantContext
{
    /// <summary>
    /// Gets the tenant identifier.
    /// </summary>
    Guid TenantId { get; }
}
