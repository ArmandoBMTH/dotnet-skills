namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;

/// <summary>
/// The expected failures of saving, with the codes of the <c>csharp-result-pattern</c> skill. Handlers translate them to
/// their own errors when they know more (<c>Persistence.Duplicate</c> on a unique SKU is <c>Product.DuplicateSku</c>).
/// </summary>
public static class PersistenceErrors
{
    /// <summary>
    /// Another operation changed the record since it was read (optimistic concurrency, 409).
    /// </summary>
    public static readonly Error Concurrency = Error.Conflict("Persistence.Concurrency", "The record was modified by another operation.");

    /// <summary>
    /// A unique index rejected the change (409).
    /// </summary>
    public static readonly Error Duplicate = Error.Conflict("Persistence.Duplicate", "A record with the same data already exists.");
}
