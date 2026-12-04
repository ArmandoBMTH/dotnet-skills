using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyApp.Validation;

/// <summary>
/// Provides syntactic checks for common international formats, independent of any validation library.
/// </summary>
/// <remarks>
/// These checks only confirm the shape of a value. Confirm ownership or existence separately: a verification
/// message for email and phone numbers, an allow-list of supported codes for currencies and countries. The
/// standards behind each limit are listed in references/formats-and-standards.md.
/// </remarks>
public static class InputFormats
{
    /// <summary>
    /// The maximum length of an email address (RFC 5321 path limit, RFC 3696 erratum 1690).
    /// </summary>
    public const int MaxEmailLength = 254;

    /// <summary>
    /// The maximum length of the local part of an email address (RFC 5321).
    /// </summary>
    public const int MaxEmailLocalPartLength = 64;

    /// <summary>
    /// The maximum length accepted for a URL. Convention, because no standard fixes one.
    /// </summary>
    public const int MaxUrlLength = 2048;

    private const int MaxDomainLabelLength = 63;
    private const int MinPhoneDigits = 7;
    private const int MaxPhoneDigits = 15;
    private const int MinIbanLength = 15;
    private const int MaxIbanLength = 34;

    private static readonly IdnMapping s_idnMapping = new() { AllowUnassigned = false, UseStd3AsciiRules = true };

    private static readonly SearchValues<char> s_domainLabelCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-");

    /// <summary>
    /// Determines whether a value is a practical email address: an ASCII dot-atom local part, a single <c>@</c> and a
    /// domain name with at least two labels and a non-numeric top-level label. Quoted local parts, IP literals and
    /// display names are rejected.
    /// </summary>
    /// <remarks>
    /// Internationalized domains are accepted only in a canonical form, Unicode or ASCII (punycode): a domain that
    /// changes when it is mapped to ASCII and back (invisible characters, full-width letters, ideographic dots,
    /// decomposed accents) is rejected, so that two different strings cannot represent the same mailbox. Look-alike
    /// letters from other scripts (a Cyrillic letter in a Latin name) are not detected.
    /// </remarks>
    /// <param name="value">The value to check.</param>
    /// <returns><see langword="true"/> when the value has the shape of an email address.</returns>
    public static bool IsEmail([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxEmailLength)
        {
            return false;
        }

        int at = value.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at > MaxEmailLocalPartLength || at != value.LastIndexOf('@') || at == value.Length - 1)
        {
            return false;
        }

        ReadOnlySpan<char> localPart = value.AsSpan(0, at);
        if (!IsDotAtom(localPart))
        {
            return false;
        }

        string domain = value[(at + 1)..];
        return IsDomainName(domain);
    }

    /// <summary>
    /// Determines whether a value is a phone number in ITU-T E.164 format: <c>+</c> followed by 7 to 15 digits,
    /// the first one not zero.
    /// </summary>
    /// <remarks>
    /// E.164 fixes the maximum of 15 digits; the minimum of 7 is a convention. Use libphonenumber-csharp
    /// (Apache-2.0) when the number must exist in a numbering plan.
    /// </remarks>
    /// <param name="value">The value to check.</param>
    /// <returns><see langword="true"/> when the value has the E.164 shape.</returns>
    public static bool IsE164PhoneNumber([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '+')
        {
            return false;
        }

        ReadOnlySpan<char> digits = value.AsSpan(1);
        return digits.Length is >= MinPhoneDigits and <= MaxPhoneDigits
            && digits[0] != '0'
            && !digits.ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>
    /// Determines whether a value has the shape of an ISO 4217 alphabetic currency code: three uppercase ASCII letters.
    /// </summary>
    /// <param name="value">The value to check.</param>
    /// <returns><see langword="true"/> when the value has the shape of a currency code.</returns>
    public static bool IsCurrencyCode([NotNullWhen(true)] string? value) =>
        value is { Length: 3 } && !value.AsSpan().ContainsAnyExceptInRange('A', 'Z');

    /// <summary>
    /// Determines whether a value has the shape of an ISO 3166-1 alpha-2 country code: two uppercase ASCII letters.
    /// </summary>
    /// <param name="value">The value to check.</param>
    /// <returns><see langword="true"/> when the value has the shape of a country code.</returns>
    public static bool IsCountryCode([NotNullWhen(true)] string? value) =>
        value is { Length: 2 } && !value.AsSpan().ContainsAnyExceptInRange('A', 'Z');

    /// <summary>
    /// Determines whether a value is an absolute HTTPS URL with a host and without user information.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host must be a DNS name in canonical form, checked with the same rules as the domain of
    /// <see cref="IsEmail(string?)"/>: invisible characters, full-width letters and ideographic dots, which
    /// <see cref="Uri"/> would silently map to another host, are rejected, and so are IP addresses and single-label
    /// hosts such as <c>localhost</c>.
    /// </para>
    /// <para>
    /// This is a format check only. Compare <see cref="Uri.IdnHost"/> with allow-lists and, before the server requests
    /// the URL, apply the SSRF controls of the <c>dotnet-owasp-security</c> skill.
    /// </para>
    /// </remarks>
    /// <param name="value">The value to check.</param>
    /// <returns>
    /// <see langword="true"/> when the value is an acceptable HTTPS URL; values with spaces, line breaks or control
    /// characters are rejected even though <see cref="Uri"/> would trim or escape them.
    /// </returns>
    public static bool IsHttpsUrl([NotNullWhen(true)] string? value) =>
        value is { Length: > 0 and <= MaxUrlLength }
        && !ContainsWhiteSpaceOrControl(value)
        && Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0
        && uri.HostNameType == UriHostNameType.Dns
        && IsDomainName(uri.Host);

    /// <summary>
    /// Determines whether a value is an International Bank Account Number (ISO 13616): a two-letter country code,
    /// check digits from 02 to 98 and up to 30 alphanumeric characters, with a valid ISO 7064 MOD 97-10 checksum.
    /// </summary>
    /// <remarks>
    /// Spaces are not accepted: normalize the electronic format (uppercase, no spaces) before calling it. The
    /// length per country is not checked; use the IBAN registry when the country is known.
    /// </remarks>
    /// <param name="value">The value to check, in electronic format.</param>
    /// <returns><see langword="true"/> when the value has the IBAN shape and a valid checksum.</returns>
    public static bool IsIban([NotNullWhen(true)] string? value)
    {
        if (value is not { Length: >= MinIbanLength and <= MaxIbanLength }
            || !char.IsAsciiLetterUpper(value[0])
            || !char.IsAsciiLetterUpper(value[1])
            || !char.IsAsciiDigit(value[2])
            || !char.IsAsciiDigit(value[3]))
        {
            return false;
        }

        // ISO 13616 check digits range from 02 to 98.
        int checkDigits = ((value[2] - '0') * 10) + (value[3] - '0');
        if (checkDigits is < 2 or > 98)
        {
            return false;
        }

        // ISO 7064 MOD 97-10: move the first four characters to the end, letters become 10 to 35.
        int remainder = 0;
        for (int offset = 0; offset < value.Length; offset++)
        {
            char character = value[(offset + 4) % value.Length];
            if (char.IsAsciiDigit(character))
            {
                remainder = ((remainder * 10) + (character - '0')) % 97;
            }
            else if (char.IsAsciiLetterUpper(character))
            {
                remainder = ((remainder * 100) + (character - 'A' + 10)) % 97;
            }
            else
            {
                return false;
            }
        }

        return remainder == 1;
    }

    private static bool ContainsWhiteSpaceOrControl(string value)
    {
        foreach (char character in value)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDotAtom(ReadOnlySpan<char> localPart)
    {
        if (localPart.IsEmpty || localPart[0] == '.' || localPart[^1] == '.' || localPart.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char character in localPart)
        {
            bool allowed = char.IsAsciiLetterOrDigit(character) || character is '.' or '!' or '#' or '$' or '%' or '&' or '\''
                or '*' or '+' or '-' or '/' or '=' or '?' or '^' or '_' or '`' or '{' or '|' or '}' or '~';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDomainName(string domain)
    {
        string asciiDomain;
        try
        {
            asciiDomain = s_idnMapping.GetAscii(domain);
        }
        catch (ArgumentException)
        {
            return false;
        }

        // The mapping silently removes invisible characters and maps full-width letters and ideographic dots, so
        // only a domain that is already canonical (Unicode or ASCII form) is accepted. Look-alike letters from other
        // scripts are valid Unicode and are not detected here.
        bool canonicalUnicode = string.Equals(s_idnMapping.GetUnicode(asciiDomain), domain, StringComparison.OrdinalIgnoreCase);
        bool canonicalAscii = string.Equals(asciiDomain, domain, StringComparison.OrdinalIgnoreCase);
        if (!canonicalUnicode && !canonicalAscii)
        {
            return false;
        }

        string[] labels = asciiDomain.Split('.');
        if (labels.Length < 2 || !labels[^1].AsSpan().ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        foreach (string label in labels)
        {
            bool validLabel = label.Length is > 0 and <= MaxDomainLabelLength
                && label[0] != '-'
                && label[^1] != '-'
                && !label.AsSpan().ContainsAnyExcept(s_domainLabelCharacters);
            if (!validLabel)
            {
                return false;
            }
        }

        return true;
    }
}
