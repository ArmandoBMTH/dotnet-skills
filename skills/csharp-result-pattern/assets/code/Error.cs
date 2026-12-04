using System.Diagnostics.CodeAnalysis;

namespace MyApp.Results;

/// <summary>
/// Represents an expected business error as an immutable value, with no exception or stack trace.
/// </summary>
[SuppressMessage("Naming", "CA1716", Justification = "Established domain name of the pattern; the code is C#.")]
public sealed record Error
{
    /// <summary>
    /// The <see cref="Metadata"/> key that stores the input property of a validation error.
    /// </summary>
    public const string PropertyKey = "property";

    private static readonly IReadOnlyDictionary<string, object?> s_emptyMetadata = new Dictionary<string, object?>();

    private Error(string code, string description, ErrorType type, IReadOnlyDictionary<string, object?>? metadata)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(description);
        Code = code;
        Description = description;
        Type = type;
        Metadata = metadata ?? s_emptyMetadata;
    }

    /// <summary>
    /// Gets the stable identifier of the error for clients and tests, for example <c>Order.NotFound</c>.
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// Gets the message for people. It must not include sensitive data.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the category of the error.
    /// </summary>
    public ErrorType Type { get; }

    /// <summary>
    /// Gets additional data attached to the error; empty when there is none.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Metadata { get; }

    /// <summary>
    /// Gets the input property associated with a validation error.
    /// </summary>
    /// <value>The property name, or <see langword="null"/> if the error is not tied to a property.</value>
    public string? Property => Metadata.TryGetValue(PropertyKey, out object? value) ? value as string : null;

    /// <summary>
    /// Creates an error for a violated business rule.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people.</param>
    /// <returns>An error of type <see cref="ErrorType.Failure"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error Failure(string code, string description) => new(code, description, ErrorType.Failure, null);

    /// <summary>
    /// Creates an error for a resource that does not exist or is not visible to the user.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people.</param>
    /// <returns>An error of type <see cref="ErrorType.NotFound"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error NotFound(string code, string description) => new(code, description, ErrorType.NotFound, null);

    /// <summary>
    /// Creates an error for an incompatible state, such as a duplicate or a concurrency conflict.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people.</param>
    /// <returns>An error of type <see cref="ErrorType.Conflict"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error Conflict(string code, string description) => new(code, description, ErrorType.Conflict, null);

    /// <summary>
    /// Creates an error for a request without authentication.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people.</param>
    /// <returns>An error of type <see cref="ErrorType.Unauthorized"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error Unauthorized(string code, string description) => new(code, description, ErrorType.Unauthorized, null);

    /// <summary>
    /// Creates an error for an authenticated user without permission.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people.</param>
    /// <returns>An error of type <see cref="ErrorType.Forbidden"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error Forbidden(string code, string description) => new(code, description, ErrorType.Forbidden, null);

    /// <summary>
    /// Creates an error for an unexpected failure that was already logged.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people; it is never exposed to clients.</param>
    /// <returns>An error of type <see cref="ErrorType.Unexpected"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error Unexpected(string code, string description) => new(code, description, ErrorType.Unexpected, null);

    /// <summary>
    /// Creates an error for invalid input data, optionally tied to an input property.
    /// </summary>
    /// <param name="code">The stable identifier of the error.</param>
    /// <param name="description">The message for people.</param>
    /// <param name="property">The name of the invalid input property, or <see langword="null"/> for the whole input.</param>
    /// <returns>An error of type <see cref="ErrorType.Validation"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    public static Error Validation(string code, string description, string? property = null) =>
        new(code, description, ErrorType.Validation,
            property is null ? null : new Dictionary<string, object?> { [PropertyKey] = property });

    /// <summary>
    /// Creates a copy of this error with an additional metadata entry.
    /// </summary>
    /// <param name="key">The metadata key; an existing entry with the same key is replaced.</param>
    /// <param name="value">The metadata value.</param>
    /// <returns>A new error with the same code, description and type, and the extended metadata.</returns>
    public Error WithMetadata(string key, object? value) =>
        new(Code, Description, Type, new Dictionary<string, object?>(Metadata) { [key] = value });

    /// <summary>
    /// Determines whether two errors have the same code and type.
    /// </summary>
    /// <remarks>
    /// The description and the metadata are ignored because the description can vary by language.
    /// </remarks>
    /// <param name="other">The error to compare with.</param>
    /// <returns><see langword="true"/> if the code and the type match; otherwise, <see langword="false"/>.</returns>
    public bool Equals(Error? other) => other is not null && Code == other.Code && Type == other.Type;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Code, Type);

    /// <inheritdoc/>
    public override string ToString() => $"{Type}: {Code} - {Description}";
}
