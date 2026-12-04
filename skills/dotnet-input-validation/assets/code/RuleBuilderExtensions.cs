using FluentValidation;
using FluentValidation.Results;

namespace MyApp.Validation;

/// <summary>
/// Provides reusable FluentValidation rules for text and common international formats, each one with a stable
/// error code.
/// </summary>
/// <remarks>
/// The format rules skip <see langword="null"/> values so that optional fields stay optional; add
/// <c>NotEmpty()</c> when the field is required. The text rules validate the value normalized by
/// <see cref="TextRules.NormalizeText(string?)"/>, which is the value the application must store.
/// </remarks>
public static class RuleBuilderExtensions
{
    /// <summary>
    /// Validates single-line text: required unless stated otherwise, a maximum length after normalization and no
    /// control, line break or bidirectional control characters.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <param name="maxLength">The maximum length in UTF-16 code units, aligned with the database column.</param>
    /// <param name="required"><see langword="true"/> to reject <see langword="null"/>, empty and white-space values.</param>
    /// <returns>The rule builder, to add conditions.</returns>
    public static IRuleBuilderOptionsConditions<T, string?> SingleLineText<T>(
        this IRuleBuilder<T, string?> ruleBuilder, int maxLength, bool required = true) =>
        ruleBuilder.Text(maxLength, required, allowLineBreaks: false);

    /// <summary>
    /// Validates multi-line text: optional unless stated otherwise, a maximum length after normalization and no
    /// control characters other than line breaks and tabs.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <param name="maxLength">The maximum length in UTF-16 code units, aligned with the database column.</param>
    /// <param name="required"><see langword="true"/> to reject <see langword="null"/>, empty and white-space values.</param>
    /// <returns>The rule builder, to add conditions.</returns>
    public static IRuleBuilderOptionsConditions<T, string?> MultiLineText<T>(
        this IRuleBuilder<T, string?> ruleBuilder, int maxLength, bool required = false) =>
        ruleBuilder.Text(maxLength, required, allowLineBreaks: true);

    /// <summary>
    /// Validates the shape of an email address with <see cref="InputFormats.IsEmail(string?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <returns>The rule builder options, to customize the rule.</returns>
    public static IRuleBuilderOptions<T, string?> Email<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder.Must(static value => value is null || InputFormats.IsEmail(value))
            .WithErrorCode("Format.Email")
            .WithMessage("'{PropertyName}' must be a valid email address.");

    /// <summary>
    /// Validates the shape of an ITU-T E.164 phone number with <see cref="InputFormats.IsE164PhoneNumber(string?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <returns>The rule builder options, to customize the rule.</returns>
    public static IRuleBuilderOptions<T, string?> E164PhoneNumber<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder.Must(static value => value is null || InputFormats.IsE164PhoneNumber(value))
            .WithErrorCode("Format.PhoneNumber")
            .WithMessage("'{PropertyName}' must be a phone number in international format, for example +14155550123.");

    /// <summary>
    /// Validates an ISO 4217 alphabetic currency code and, optionally, that it belongs to the supported set.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <param name="supported">The currencies the application accepts; <see langword="null"/> to check only the shape.</param>
    /// <returns>The rule builder options, to customize the rule.</returns>
    public static IRuleBuilderOptions<T, string?> IsoCurrencyCode<T>(
        this IRuleBuilder<T, string?> ruleBuilder, IReadOnlySet<string>? supported = null) =>
        ruleBuilder.Must(value => value is null || (InputFormats.IsCurrencyCode(value) && (supported is null || supported.Contains(value))))
            .WithErrorCode("Format.CurrencyCode")
            .WithMessage("'{PropertyName}' must be a supported ISO 4217 currency code.");

    /// <summary>
    /// Validates an ISO 3166-1 alpha-2 country code and, optionally, that it belongs to the supported set.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <param name="supported">The countries the application accepts; <see langword="null"/> to check only the shape.</param>
    /// <returns>The rule builder options, to customize the rule.</returns>
    public static IRuleBuilderOptions<T, string?> IsoCountryCode<T>(
        this IRuleBuilder<T, string?> ruleBuilder, IReadOnlySet<string>? supported = null) =>
        ruleBuilder.Must(value => value is null || (InputFormats.IsCountryCode(value) && (supported is null || supported.Contains(value))))
            .WithErrorCode("Format.CountryCode")
            .WithMessage("'{PropertyName}' must be a supported ISO 3166-1 alpha-2 country code.");

    /// <summary>
    /// Validates an absolute HTTPS URL with <see cref="InputFormats.IsHttpsUrl(string?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="ruleBuilder">The rule builder of the property.</param>
    /// <returns>The rule builder options, to customize the rule.</returns>
    public static IRuleBuilderOptions<T, string?> HttpsUrl<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder.Must(static value => value is null || InputFormats.IsHttpsUrl(value))
            .WithErrorCode("Format.Url")
            .WithMessage("'{PropertyName}' must be an absolute HTTPS URL.");

    private static IRuleBuilderOptionsConditions<T, string?> Text<T>(
        this IRuleBuilder<T, string?> ruleBuilder, int maxLength, bool required, bool allowLineBreaks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);
        return ruleBuilder.Custom((value, context) =>
        {
            string? normalized = TextRules.NormalizeText(value);
            if (string.IsNullOrEmpty(normalized))
            {
                if (required)
                {
                    context.AddFailure(new ValidationFailure(context.PropertyPath, $"'{context.DisplayName}' is required.")
                    {
                        ErrorCode = "Text.Required",
                    });
                }

                return;
            }

            if (normalized.Length > maxLength)
            {
                context.AddFailure(new ValidationFailure(context.PropertyPath, $"'{context.DisplayName}' must be {maxLength} characters or fewer.")
                {
                    ErrorCode = "Text.TooLong",
                });
            }

            if (TextRules.HasUnsafeCharacters(normalized, allowLineBreaks))
            {
                context.AddFailure(new ValidationFailure(context.PropertyPath, $"'{context.DisplayName}' contains characters that are not allowed.")
                {
                    ErrorCode = "Text.InvalidCharacters",
                });
            }
        });
    }
}
