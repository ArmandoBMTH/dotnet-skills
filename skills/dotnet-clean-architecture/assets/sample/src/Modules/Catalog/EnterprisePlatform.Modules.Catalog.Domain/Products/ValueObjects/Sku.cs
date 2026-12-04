using System.Text.RegularExpressions;

namespace EnterprisePlatform.Modules.Catalog.Domain.Products.ValueObjects;

/// <summary>
/// A stock-keeping unit: 3 to 32 upper-case letters, digits and dashes, normalized to upper case.
/// </summary>
public sealed partial record Sku
{
    private Sku(string value) => Value = value;

    /// <summary>
    /// Gets the normalized value.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Validates and normalizes a SKU.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <returns>The SKU, or <see cref="ProductErrors.InvalidSku"/>.</returns>
    public static Result<Sku> Create(string? value)
    {
        string normalized = value?.Trim().ToUpperInvariant() ?? string.Empty;
        return Pattern().IsMatch(normalized) ? new Sku(normalized) : ProductErrors.InvalidSku;
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    [GeneratedRegex(@"\A[A-Z0-9-]{3,32}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Pattern();
}
