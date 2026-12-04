using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MyApp.Validation.Caching;

/// <summary>
/// Builds cache keys from validated parts, so that a key can neither collide with another one nor be controlled by
/// the client.
/// </summary>
/// <remarks>
/// <para>
/// A key has the form <c>area:v1:segment:segment</c>. Identifier segments accept only <c>[A-Za-z0-9._-]</c>, so the
/// separator can never appear inside a segment. Free text (search terms, filters) goes through
/// <see cref="AppendHashed(string)"/> or, for personal data, <see cref="AppendKeyedHash(string, ReadOnlySpan{byte})"/>,
/// which store a digest instead of the text, so the key keeps a fixed size and the text is not readable in it.
/// </para>
/// <para>
/// Invalid segments throw <see cref="ArgumentException"/>: the values must have been validated at the boundary
/// before they reach the cache, so an invalid segment here is a programming error.
/// </para>
/// </remarks>
public sealed class CacheKeyBuilder
{
    /// <summary>
    /// The default maximum length of a key, below the 1024-character default of <c>HybridCacheOptions.MaximumKeyLength</c>.
    /// </summary>
    public const int DefaultMaxLength = 512;

    /// <summary>
    /// The maximum length of a single identifier segment.
    /// </summary>
    public const int MaxSegmentLength = 128;

    private const char Separator = ':';

    private static readonly SearchValues<char> s_segmentCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-");

    // Throws on lone surrogates instead of replacing them with U+FFFD, so different inputs cannot share a key.
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly StringBuilder _builder = new();
    private readonly int _maxLength;

    /// <summary>
    /// Initializes a new instance of the <see cref="CacheKeyBuilder"/> class.
    /// </summary>
    /// <param name="area">The area or entity the key belongs to, for example <c>orders</c>.</param>
    /// <param name="version">The version of the cached value shape; increase it when the cached type changes.</param>
    /// <param name="maxLength">The maximum length of the final key.</param>
    public CacheKeyBuilder(string area, int version, int maxLength = DefaultMaxLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 16);
        _maxLength = maxLength;
        Append(area);
        Append(string.Create(CultureInfo.InvariantCulture, $"v{version}"));
    }

    /// <summary>
    /// Appends an identifier segment: a tenant, an entity identifier, a culture name or a page number.
    /// </summary>
    /// <param name="segment">The segment; only letters, digits, dot, underscore and hyphen are accepted.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <exception cref="ArgumentException">The segment is empty, too long or contains other characters.</exception>
    public CacheKeyBuilder Append(string segment)
    {
        ArgumentException.ThrowIfNullOrEmpty(segment);
        if (segment.Length > MaxSegmentLength || segment.AsSpan().ContainsAnyExcept(s_segmentCharacters))
        {
            throw new ArgumentException("The cache key segment must be 1 to 128 characters of [A-Za-z0-9._-].", nameof(segment));
        }

        return AppendRaw(segment);
    }

    /// <summary>
    /// Appends an identifier segment from a <see cref="Guid"/>.
    /// </summary>
    /// <param name="segment">The identifier.</param>
    /// <returns>The same builder, for chaining.</returns>
    public CacheKeyBuilder Append(Guid segment) => AppendRaw(segment.ToString("N"));

    /// <summary>
    /// Appends an identifier segment from an integer.
    /// </summary>
    /// <param name="segment">The number.</param>
    /// <returns>The same builder, for chaining.</returns>
    public CacheKeyBuilder Append(long segment) =>
        AppendRaw(segment.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Appends free text as the hexadecimal SHA-256 digest of its UTF-8 bytes.
    /// </summary>
    /// <remarks>
    /// Normalize the text first (the same normalization the query uses), so that equivalent inputs share the entry. A
    /// plain digest hides the text from casual reading but a short or predictable value (an email address, a phone
    /// number) can be recovered by hashing guesses: use <see cref="AppendKeyedHash(string, ReadOnlySpan{byte})"/> for
    /// personal data.
    /// </remarks>
    /// <param name="value">The free text, already validated and normalized.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains invalid UTF-16.</exception>
    public CacheKeyBuilder AppendHashed(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        byte[] digest = SHA256.HashData(s_strictUtf8.GetBytes(value));
        return AppendRaw(Convert.ToHexStringLower(digest));
    }

    /// <summary>
    /// Appends free text as the hexadecimal HMAC-SHA256 of its UTF-8 bytes, computed with a secret key.
    /// </summary>
    /// <remarks>
    /// Use it for personal data: without the key, the value cannot be recovered by hashing guesses. Keep the key in the
    /// secret store and rotate it together with the cache version.
    /// </remarks>
    /// <param name="value">The free text, already validated and normalized.</param>
    /// <param name="key">The secret key, at least 32 bytes.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains invalid UTF-16 or the key is too short.</exception>
    public CacheKeyBuilder AppendKeyedHash(string value, ReadOnlySpan<byte> key)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (key.Length < 32)
        {
            throw new ArgumentException("The key must be at least 32 bytes.", nameof(key));
        }

        byte[] digest = HMACSHA256.HashData(key, s_strictUtf8.GetBytes(value));
        return AppendRaw(Convert.ToHexStringLower(digest));
    }

    /// <summary>
    /// Returns the key.
    /// </summary>
    /// <returns>The key, for example <c>orders:v1:tenant-a:5f2b...</c>.</returns>
    public string Build() => _builder.ToString();

    /// <inheritdoc/>
    public override string ToString() => Build();

    private CacheKeyBuilder AppendRaw(string segment)
    {
        int newLength = _builder.Length + (_builder.Length == 0 ? 0 : 1) + segment.Length;
        if (newLength > _maxLength)
        {
            throw new ArgumentException($"The cache key would exceed {_maxLength} characters.", nameof(segment));
        }

        if (_builder.Length > 0)
        {
            _builder.Append(Separator);
        }

        _builder.Append(segment);
        return this;
    }
}
