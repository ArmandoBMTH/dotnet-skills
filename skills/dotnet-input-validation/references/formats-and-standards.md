# Formats and standards

Validate formats against the international standard that defines them, and keep the length limits
aligned with the database (`DbFieldLengths` and data-type guidance of the `entity-framework-core`
skill).

## Contents
- [Common fields](#common-fields)
- [Email addresses](#email-addresses)
- [Phone numbers](#phone-numbers)
- [Codes: currency, country, language, time zone](#codes-currency-country-language-time-zone)
- [Dates and times](#dates-and-times)
- [Money and quantities](#money-and-quantities)
- [Identifiers](#identifiers)
- [URLs](#urls)
- [Names and free text](#names-and-free-text)
- [Passwords](#passwords)
- [Regular expressions](#regular-expressions)

## Common fields

| Field | Standard | Check | Asset |
|---|---|---|---|
| Email | RFC 5321 (lengths), RFC 5322 (syntax) | Practical dot-atom syntax, ≤ 254, local part ≤ 64, public domain | `InputFormats.IsEmail`, `Email()` |
| Phone | ITU-T E.164 | `+` and up to 15 digits | `InputFormats.IsE164PhoneNumber`, `E164PhoneNumber()` |
| Currency | ISO 4217 | Three uppercase letters + supported set | `InputFormats.IsCurrencyCode`, `IsoCurrencyCode()` |
| Country | ISO 3166-1 alpha-2 | Two uppercase letters + supported set | `InputFormats.IsCountryCode`, `IsoCountryCode()` |
| Bank account | ISO 13616 (IBAN), ISO 7064 MOD 97-10 | Shape, check digits 02 to 98, checksum | `InputFormats.IsIban` |
| Language | IETF BCP 47 | Allow-list of supported cultures | — |
| Time zone | IANA time zone database | `TimeZoneInfo.TryFindSystemTimeZoneById` + allow-list | — |
| Date and time | ISO 8601 / RFC 3339 | `DateOnly`, `DateTimeOffset` binding; range | — |
| UUID | RFC 9562 | `Guid` binding; not `Guid.Empty` | — |
| URL | RFC 3986 | Absolute, `https`, no user information, ≤ 2,048 | `InputFormats.IsHttpsUrl`, `HttpsUrl()` |
| Free text | Unicode | Normalized, no control or bidirectional characters, ≤ column length | `SingleLineText()`, `MultiLineText()` |

## Email addresses

- RFC 5322 allows forms almost no system accepts (quoted local parts, comments, IP literals).
  Validate a **practical** subset and confirm the address with a verification message: syntax
  never proves that an address exists or belongs to the user.
- `EmailAddressAttribute` accepts `x y@z` and `Name <a@b.co>`; `MailAddress.TryCreate` accepts the
  same and returns a **different** address (`y@z`, `a@b.co`). Both were verified on .NET 10. Do not
  use either alone.
- Internationalized domains are converted with `IdnMapping` (UTS #46) and accepted only in their
  canonical form: `InputFormats.IsEmail` rejects a domain that changes when mapped to ASCII and back
  (zero-width or soft-hyphen characters, full-width letters, ideographic dots, decomposed accents),
  because the mapping would silently turn it into another, equal-looking address. The ASCII
  (punycode) form of a valid domain (`xn--bcher-kva.example`) is accepted. A numeric top-level
  label (`user@192.168.0.1`, `user@example.123`) is rejected too (RFC 3696).
- Look-alike letters from other scripts (a Cyrillic `а` in `apple.com`) are valid Unicode and pass
  the format check; detecting them needs UTS #39 confusable checks or a per-domain allow-list.
- Internationalized local parts (RFC 6531) are rejected by `InputFormats.IsEmail`; accept them only
  when your mail provider supports SMTPUTF8.
- Compare and deduplicate addresses case-insensitively in the domain; store the address as
  entered after trimming.

## Phone numbers

- E.164: `+`, a country code and a national number, 15 digits at most. Store phone numbers in
  E.164, display them formatted.
- The shape check does not know numbering plans. For real validation (valid ranges per country,
  mobile or fixed line) use `libphonenumber-csharp` (Apache-2.0), and confirm ownership with a
  one-time code.

## Codes: currency, country, language, time zone

- Check the **shape** (letters and length) and then membership in the set the **business
  supports**, not in every code the standard defines: a valid ISO code the system cannot handle
  is still invalid input.
- Codes are case-sensitive in the contract (`EUR`, `DE`); do not upper-case silently.
- Currencies: the number of decimal places is defined per currency by ISO 4217 (minor units);
  validate amounts against it.
- Languages: compare against the list of cultures the application is localized for;
  `CultureInfo.GetCultureInfo` accepts many names and, depending on the platform's ICU mode, may
  create cultures that do not exist.
- Time zones: accept IANA identifiers from an allow-list; Windows and IANA identifiers both work on
  .NET 10 with ICU, but the contract should state one.

## Dates and times

- Bind `DateOnly` for dates, `DateTimeOffset` for instants (ISO 8601 / RFC 3339 with an offset);
  reject instants without an offset when the meaning depends on it.
- Ranges are business rules with explicit bounds: a birth date not in the future and not before
  a minimum, a delivery date not in the past. Use an injected `TimeProvider`, never
  `DateTime.UtcNow`, so the rule is testable.
- Periods: `end >= start` and a maximum length (a report over 100 years is a denial of service).

## Money and quantities

- `decimal` for money; validate scale (`PrecisionScale(19, 4)` in FluentValidation) and range;
  align with the column precision (the `entity-framework-core` skill).
- Quantities: a positive range with a business maximum; prevent negative values that invert the
  meaning (a negative quantity that becomes a refund).
- Percentages: `0` to `100` (or `0` to `1`) with an explicit scale.

## Identifiers

- Bind to `Guid`, `int` or `long`; reject `Guid.Empty` and non-positive numbers.
- Do not expose sequential identifiers where enumeration matters; validation does not replace
  authorization (an existing id of another tenant is a `NotFound`, decided in the handler).
- Slugs and user names: `[a-z0-9-]` (or the set you need), a length range, normalized with
  `TextRules.NormalizeIdentifier`, unique in the database.

## URLs

- `Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)`, scheme allow-list (`https`), no user
  information, a host, maximum length. Reject spaces, line breaks and control characters first:
  `Uri` trims or escapes them, so `"https://example.com\n"` would otherwise pass.
- The host must be a DNS name in canonical form: `InputFormats.IsHttpsUrl` rejects hosts that `Uri`
  would silently change (zero-width characters, ideographic dots such as `example.com。evil.com`,
  which becomes `example.com.evil.com`), IP addresses and single-label hosts.
- Compare `uri.IdnHost` (the ASCII host) with allow-lists and SSRF rules, never the raw text.
- A valid URL can still target internal services: before the server requests it, apply the SSRF
  controls of the `dotnet-owasp-security` skill (resolve, block private ranges, no redirects to
  other hosts).
- Redirect targets after login: only local URLs (`Url.IsLocalUrl`, `LocalRedirect`).

## Names and free text

- Do not restrict names to `[A-Za-z]`: people's names include accents, apostrophes, hyphens,
  spaces and non-Latin scripts. Restrict length and unsafe characters instead.
- Trim and normalize to NFC; reject control and bidirectional override characters.
- Free text is **output-encoded** when displayed (Razor does it); it is never interpreted as HTML
  unless it is rich text sanitized with `HtmlSanitizer`.
- Multi-line text: allow line breaks and tabs only.

## Passwords

Follow NIST SP 800-63B (revision 4) and the OWASP Authentication Cheat Sheet:

- Minimum length 15 when the password is the only factor, 8 when it is part of multi-factor
  authentication; accept at least 64 characters.
- No composition rules (one uppercase, one symbol) and no periodic expiration.
- Accept all printing ASCII characters, the space and Unicode; normalize with NFKC or NFKD before
  hashing; do not trim.
- Reject passwords found in breach corpora and common or context-specific words.
- Hashing and storage: the `dotnet-owasp-security` skill (cryptography reference).

## Regular expressions

- Prefer explicit checks (`SearchValues`, `char.IsAsciiDigit`) for simple shapes: faster and
  without ReDoS risk.
- When a regex is clearer, use `[GeneratedRegex]` with a timeout or `RegexOptions.NonBacktracking`:

```csharp
public static partial class ProductCodes
{
    // \A and \z anchor the whole string: in .NET, $ also matches before a final line feed.
    [GeneratedRegex(@"\A[A-Z]{3}-[0-9]{4,8}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Pattern();

    public static bool IsValid(string? value) => value is { Length: <= 12 } && Pattern().IsMatch(value);
}
```

- `^...$` accepts `"ABC-1234\n"` in .NET (verified on .NET 10); use `\A...\z`. The
  `RegularExpressionAttribute` of DataAnnotations requires the match to cover the whole value, so
  it is not affected.
- FluentValidation's `Matches("^...$")` has the same problem (`"A\n"` passes `Matches("^A$")`,
  verified with 12.2.0): write `Matches(@"\A...\z")`.
- Check the length **before** running the regex.
- Treat `RegexMatchTimeoutException` as invalid input (fail closed), never as valid.
