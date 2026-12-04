namespace MyApp.Data;

/// <summary>
/// Provides the maximum lengths of text columns by the semantic use of the data.
/// </summary>
/// <remarks>
/// <para>
/// Use them in the configurations (<c>HasMaxLength(DbFieldLengths.Email)</c>) and in the API validations
/// so that both match.
/// </para>
/// <para>
/// "Standard" marks a limit defined by an international standard; "Convention" marks a reasoned design
/// decision that you can adjust to your business, documenting the change. Sources in references/data-types.md.
/// If your domain follows an official specification (banking, healthcare...), add its limits
/// here, extracted with scripts/extract-xsd-limits.sh.
/// </para>
/// </remarks>
public static class DbFieldLengths
{
    /// <summary>
    /// The length of given names or one family name. Convention.
    /// </summary>
    public const int PersonName = 100;

    /// <summary>
    /// The length of the full name of a person. Convention.
    /// </summary>
    public const int FullName = 200;

    /// <summary>
    /// The length of a legal or registered organization name. Convention.
    /// </summary>
    public const int OrganizationName = 300;

    /// <summary>
    /// The length of an email address. Standard: RFC 5321 and RFC 3696 (erratum 1690).
    /// </summary>
    public const int Email = 254;

    /// <summary>
    /// The length of a phone number with "+" and up to 15 digits. Standard: ITU-T E.164.
    /// </summary>
    public const int PhoneE164 = 16;

    /// <summary>
    /// The length of a URL. Practical convention, because there is no normative limit.
    /// </summary>
    public const int Url = 2048;

    /// <summary>
    /// The length of a user name. Convention.
    /// </summary>
    public const int UserName = 64;

    /// <summary>
    /// The length of an account number assigned by the business or a registry. Convention.
    /// </summary>
    public const int AccountNumber = 30;

    /// <summary>
    /// The length of a two-letter country code. Standard: ISO 3166-1 alpha-2.
    /// </summary>
    public const int CountryIso2 = 2;

    /// <summary>
    /// The length of a three-letter country code. Standard: ISO 3166-1 alpha-3.
    /// </summary>
    public const int CountryIso3 = 3;

    /// <summary>
    /// The length of a currency code. Standard: ISO 4217.
    /// </summary>
    public const int CurrencyIso = 3;

    /// <summary>
    /// The practical length of a language tag. Standard: BCP 47 (RFC 5646).
    /// </summary>
    public const int LanguageTag = 35;

    /// <summary>
    /// The length of an IBAN. Standard: ISO 13616.
    /// </summary>
    public const int Iban = 34;

    /// <summary>
    /// The length of a BIC (SWIFT code). Standard: ISO 9362.
    /// </summary>
    public const int Bic = 11;

    /// <summary>
    /// The length of a UUID as text with hyphens; prefer storing a <see cref="Guid"/>. Standard: RFC 9562.
    /// </summary>
    public const int UuidText = 36;

    /// <summary>
    /// The length of an address line. Convention.
    /// </summary>
    public const int AddressLine = 200;

    /// <summary>
    /// The length of a city name. Convention.
    /// </summary>
    public const int City = 100;

    /// <summary>
    /// The length of a state or province name. Convention.
    /// </summary>
    public const int Region = 100;

    /// <summary>
    /// The length of a postal code, whose format varies by country. Convention.
    /// </summary>
    public const int PostalCode = 20;

    /// <summary>
    /// The length of an ASCII code such as a SKU or an internal key. Convention.
    /// </summary>
    public const int Code = 50;

    /// <summary>
    /// The length of a document number or series. Convention.
    /// </summary>
    public const int DocumentNumber = 40;

    /// <summary>
    /// The length of a title or a product name. Convention.
    /// </summary>
    public const int Title = 200;

    /// <summary>
    /// The length of a description. Convention.
    /// </summary>
    public const int Description = 1000;

    /// <summary>
    /// The length of free-form notes: the maximum <c>nvarchar(n)</c> without using <c>(max)</c>. Convention.
    /// </summary>
    public const int Notes = 4000;

    /// <summary>
    /// The length of an enum stored as text. Convention.
    /// </summary>
    public const int EnumText = 30;

    /// <summary>
    /// The longest textual form of an IPv6 address; use <c>inet</c> in PostgreSQL. Standard.
    /// </summary>
    public const int IpAddress = 45;

    /// <summary>
    /// The length of a SHA-256 hash in hexadecimal (32 bytes); prefer <c>binary(32)</c> or <c>bytea</c>. Standard.
    /// </summary>
    public const int Sha256Hex = 64;

    /// <summary>
    /// The length of a media type, with a type and a subtype of up to 127 characters each. Standard: RFC 6838.
    /// </summary>
    public const int MimeType = 255;

    /// <summary>
    /// The length of a file name, the usual file system limit. Convention.
    /// </summary>
    public const int FileName = 255;
}
