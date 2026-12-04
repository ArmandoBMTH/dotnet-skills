namespace MyApp.Problems;

/// <summary>
/// Describes a problem type of the API (RFC 9457): the URI that identifies it, its human-readable title and the
/// HTTP status code it is used with.
/// </summary>
/// <remarks>
/// The type URI is the identifier clients rely on, so it never changes once published. Its documentation page
/// explains the problem and how to fix it; clients must not dereference it automatically.
/// </remarks>
public sealed record ProblemType
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProblemType"/> class.
    /// </summary>
    /// <param name="type">The absolute URI that identifies the problem type.</param>
    /// <param name="title">A short, human-readable summary of the problem type, the same for every occurrence.</param>
    /// <param name="status">The HTTP status code used with this problem type, from 400 to 599.</param>
    /// <exception cref="ArgumentException">The URI is relative or the title is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The status code is not an error status code.</exception>
    public ProblemType(Uri type, string title, int status)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (!type.IsAbsoluteUri)
        {
            throw new ArgumentException("The problem type must be an absolute URI.", nameof(type));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(status, 400);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(status, 599);
        Type = type;
        Title = title;
        Status = status;
    }

    /// <summary>
    /// Gets the absolute URI that identifies the problem type.
    /// </summary>
    public Uri Type { get; }

    /// <summary>
    /// Gets the short, human-readable summary of the problem type.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the HTTP status code used with the problem type.
    /// </summary>
    public int Status { get; }
}
