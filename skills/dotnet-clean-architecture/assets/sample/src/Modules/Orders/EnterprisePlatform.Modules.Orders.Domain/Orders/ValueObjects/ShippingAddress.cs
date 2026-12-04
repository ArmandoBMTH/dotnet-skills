namespace EnterprisePlatform.Modules.Orders.Domain.Orders.ValueObjects;

/// <summary>
/// Where an order is delivered. The country is an ISO 3166-1 alpha-2 code.
/// </summary>
public sealed record ShippingAddress
{
    /// <summary>
    /// The maximum length of the street and city.
    /// </summary>
    public const int LineMaxLength = 200;

    /// <summary>
    /// The maximum length of the postal code.
    /// </summary>
    public const int PostalCodeMaxLength = 20;

    private static readonly Error s_invalid = Error.Validation("Order.InvalidAddress", "The shipping address is incomplete or too long.", "shippingAddress");

    private ShippingAddress(string street, string city, string postalCode, string countryCode)
    {
        Street = street;
        City = city;
        PostalCode = postalCode;
        CountryCode = countryCode;
    }

    /// <summary>
    /// Gets the street and number.
    /// </summary>
    public string Street { get; }

    /// <summary>
    /// Gets the city.
    /// </summary>
    public string City { get; }

    /// <summary>
    /// Gets the postal code.
    /// </summary>
    public string PostalCode { get; }

    /// <summary>
    /// Gets the ISO 3166-1 alpha-2 country code, upper case.
    /// </summary>
    public string CountryCode { get; }

    /// <summary>
    /// Validates and normalizes an address.
    /// </summary>
    /// <param name="street">The street and number.</param>
    /// <param name="city">The city.</param>
    /// <param name="postalCode">The postal code.</param>
    /// <param name="countryCode">The country code.</param>
    /// <returns>The address, or a validation error.</returns>
    public static Result<ShippingAddress> Create(string? street, string? city, string? postalCode, string? countryCode)
    {
        string normalizedStreet = street?.Trim() ?? string.Empty;
        string normalizedCity = city?.Trim() ?? string.Empty;
        string normalizedPostalCode = postalCode?.Trim() ?? string.Empty;
        string normalizedCountry = countryCode?.Trim().ToUpperInvariant() ?? string.Empty;
        bool valid = normalizedStreet.Length is > 0 and <= LineMaxLength
            && normalizedCity.Length is > 0 and <= LineMaxLength
            && normalizedPostalCode.Length is > 0 and <= PostalCodeMaxLength
            && normalizedCountry.Length == 2 && normalizedCountry.All(char.IsAsciiLetterUpper);
        return valid ? new ShippingAddress(normalizedStreet, normalizedCity, normalizedPostalCode, normalizedCountry) : s_invalid;
    }
}
