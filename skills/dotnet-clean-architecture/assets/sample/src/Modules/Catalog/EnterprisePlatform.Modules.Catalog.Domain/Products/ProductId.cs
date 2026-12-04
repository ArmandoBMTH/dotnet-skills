namespace EnterprisePlatform.Modules.Catalog.Domain.Products;

/// <summary>
/// The identifier of a product, a strongly typed value so it cannot be confused with another aggregate's identifier.
/// </summary>
/// <param name="Value">The underlying value.</param>
public readonly record struct ProductId(Guid Value)
{
    /// <summary>
    /// Creates a new, time-ordered identifier.
    /// </summary>
    /// <returns>The identifier.</returns>
    public static ProductId New() => new(Guid.CreateVersion7());
}
