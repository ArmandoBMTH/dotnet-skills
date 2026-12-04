using System.Globalization;

namespace MyApp.ServerSentEvents.Valkey;

/// <summary>
/// Compares Valkey stream entry identifiers (<c>milliseconds-sequence</c>), which are also the event identifiers of a
/// stream shared through <see cref="ValkeySseBackplane"/>.
/// </summary>
public static class ValkeyStreamId
{
    /// <summary>
    /// Returns whether the first identifier is positioned after the second; <see langword="false"/> when either is not a
    /// stream identifier. Use it as <see cref="SseEventHubOptions.IsAfter"/>.
    /// </summary>
    /// <param name="first">The identifier to test.</param>
    /// <param name="second">The identifier to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="first"/> comes after <paramref name="second"/>.</returns>
    public static bool IsAfter(string first, string second) =>
        TryParse(first, out (ulong Milliseconds, ulong Sequence) a)
        && TryParse(second, out (ulong Milliseconds, ulong Sequence) b)
        && a.CompareTo(b) > 0;

    /// <summary>
    /// Parses a stream identifier.
    /// </summary>
    /// <param name="value">The identifier, for example <c>1767225600000-3</c>.</param>
    /// <param name="id">The time and sequence parts.</param>
    /// <returns><see langword="true"/> when the value is a stream identifier.</returns>
    public static bool TryParse(string? value, out (ulong Milliseconds, ulong Sequence) id)
    {
        id = default;
        int separator = value?.IndexOf('-', StringComparison.Ordinal) ?? -1;
        if (separator <= 0
            || !ulong.TryParse(value.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out ulong milliseconds)
            || !ulong.TryParse(value.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out ulong sequence))
        {
            return false;
        }

        id = (milliseconds, sequence);
        return true;
    }
}
