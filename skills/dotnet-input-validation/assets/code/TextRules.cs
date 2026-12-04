using System.Buffers;
using System.Globalization;
using System.Text;

namespace MyApp.Validation;

/// <summary>
/// Normalizes free text and detects characters that must never be accepted in text input.
/// </summary>
/// <remarks>
/// <para>
/// Validate the normalized value and store the same normalized value: <see cref="NormalizeText"/> trims and applies
/// Unicode Normalization Form C, which keeps the meaning of the text. For identifiers that are compared (user
/// names, slugs, tags) use <see cref="NormalizeIdentifier"/>, which also applies compatibility mapping and lowercase.
/// </para>
/// <para>
/// Unsafe characters are:
/// <list type="bullet">
/// <item><description>control characters, except line feed, carriage return and tab in multi-line text;</description></item>
/// <item><description>the Unicode line and paragraph separators (U+2028, U+2029), which some clients render as line breaks;</description></item>
/// <item><description>invisible format characters (Unicode category Cf) and other default-ignorable code points:
/// bidirectional embedding, override and isolate controls (used to disguise text, CVE-2021-42574), zero-width space,
/// soft hyphen, byte order mark, word joiner, tag characters, the combining grapheme joiner and Hangul fillers (used to
/// hide text or to fake empty names). Only the zero-width joiner and non-joiner, the left-to-right, right-to-left and
/// Arabic letter marks and the variation selectors are allowed, because written languages and emoji need them;</description></item>
/// <item><description>Unicode noncharacters (U+FDD0 to U+FDEF and U+xxFFFE, U+xxFFFF);</description></item>
/// <item><description>invalid UTF-16 (lone surrogates), which also breaks normalization, JSON and databases.</description></item>
/// </list>
/// Emoji that use tag characters (subdivision flags) are therefore rejected. Private-use characters and visible blanks
/// such as the Braille pattern blank are not rejected.
/// </para>
/// </remarks>
public static class TextRules
{
    private static readonly SearchValues<char> s_allowedFormatCharacters =
        SearchValues.Create("\u200C\u200D\u200E\u200F\u061C");

    /// <summary>
    /// Trims the text and applies Unicode Normalization Form C.
    /// </summary>
    /// <param name="value">The text received from the client.</param>
    /// <returns>
    /// The normalized text, <see langword="null"/> for <see langword="null"/>, or the trimmed text without normalization
    /// when it contains invalid UTF-16 (the validation rules reject it).
    /// </returns>
    public static string? NormalizeText(string? value)
    {
        if (value is null)
        {
            return null;
        }

        string trimmed = value.Trim();
        return IsWellFormedUtf16(trimmed) ? trimmed.Normalize(NormalizationForm.FormC) : trimmed;
    }

    /// <summary>
    /// Trims the text, applies Unicode Normalization Form KC and converts it to lowercase invariant text, so that
    /// compatibility variants (full-width letters, ligatures) and case differences compare as equal.
    /// </summary>
    /// <remarks>
    /// This is a simple lowercase mapping, not full Unicode case folding (the German sharp s does not match <c>SS</c>), and it does not detect look-alike characters from other scripts (confusables). Restrict
    /// identifiers to an allow-list such as <c>[a-z0-9-]</c> when they must not be spoofed.
    /// </remarks>
    /// <param name="value">The identifier received from the client.</param>
    /// <returns>The canonical form of the identifier.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains invalid UTF-16.</exception>
    public static string NormalizeIdentifier(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
    }

    /// <summary>
    /// Determines whether the text contains control characters, line or paragraph separators, invisible format
    /// characters or invalid UTF-16.
    /// </summary>
    /// <param name="value">The text to inspect.</param>
    /// <param name="allowLineBreaks"><see langword="true"/> to accept carriage return, line feed and tab (multi-line text).</param>
    /// <returns><see langword="true"/> when the text contains at least one unsafe character.</returns>
    public static bool HasUnsafeCharacters(ReadOnlySpan<char> value, bool allowLineBreaks = false)
    {
        ReadOnlySpan<char> remaining = value;
        while (!remaining.IsEmpty)
        {
            OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune, out int consumed);
            if (status != OperationStatus.Done)
            {
                return true;
            }

            bool isAllowedLineBreak = allowLineBreaks && rune.Value is '\n' or '\r' or '\t';
            if ((Rune.IsControl(rune) && !isAllowedLineBreak) || IsInvisibleOrSeparator(rune))
            {
                return true;
            }

            remaining = remaining[consumed..];
        }

        return false;
    }

    /// <summary>
    /// Determines whether the text is well-formed UTF-16, that is, it has no lone surrogates.
    /// </summary>
    /// <param name="value">The text to inspect.</param>
    /// <returns><see langword="true"/> when every surrogate is part of a valid pair.</returns>
    public static bool IsWellFormedUtf16(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> remaining = value;
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out int consumed) != OperationStatus.Done)
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }

    private static bool IsInvisibleOrSeparator(Rune rune)
    {
        int value = rune.Value;
        UnicodeCategory category = Rune.GetUnicodeCategory(rune);
        if (category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator || IsNoncharacter(value))
        {
            return true;
        }

        if (rune.IsBmp && s_allowedFormatCharacters.Contains((char)value))
        {
            return false;
        }

        return category == UnicodeCategory.Format || IsDefaultIgnorable(value);
    }

    // Unicode noncharacters: U+FDD0 to U+FDEF and the last two code points of every plane.
    private static bool IsNoncharacter(int value) =>
        value is >= 0xFDD0 and <= 0xFDEF || (value & 0xFFFE) == 0xFFFE;

    // Default_Ignorable_Code_Point characters that are not format characters, except the variation selectors that
    // emoji and ideographs need: the combining grapheme joiner, Hangul fillers, Khmer inherent vowels and the reserved
    // ranges.
    private static bool IsDefaultIgnorable(int value) =>
        value is 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x3164 or 0xFFA0
            or (>= 0x2065 and <= 0x206F)
            or (>= 0xFFF0 and <= 0xFFF8)
            or (>= 0xE0000 and <= 0xE0FFF and not (>= 0xE0100 and <= 0xE01EF));
}
