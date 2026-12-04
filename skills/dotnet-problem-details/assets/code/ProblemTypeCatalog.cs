using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace MyApp.Problems;

/// <summary>
/// Maps stable error codes (the <c>errorCodes</c> extension) to the documented problem types of the API.
/// </summary>
/// <remarks>
/// Build it once at startup, then pass it to
/// <see cref="ProblemDetailsServiceCollectionExtensions.AddStandardProblemDetails"/>, which freezes it. Codes without an
/// entry keep the default type of their status code, which is valid: register only the problems whose type adds
/// meaning beyond the status code.
/// </remarks>
public sealed class ProblemTypeCatalog
{
    private readonly Dictionary<string, ProblemType> _entries = new(StringComparer.Ordinal);
    private FrozenDictionary<string, ProblemType>? _frozen;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProblemTypeCatalog"/> class.
    /// </summary>
    /// <param name="documentationBase">
    /// The absolute URI under which the problem types are documented, ending in <c>/</c>, for example
    /// <c>https://api.example.com/problems/</c>.
    /// </param>
    /// <exception cref="ArgumentException">The URI is relative or does not end in <c>/</c>.</exception>
    public ProblemTypeCatalog(Uri documentationBase)
    {
        ArgumentNullException.ThrowIfNull(documentationBase);
        if (!documentationBase.IsAbsoluteUri || !documentationBase.AbsolutePath.EndsWith('/'))
        {
            throw new ArgumentException("The documentation base must be an absolute URI that ends in '/'.", nameof(documentationBase));
        }

        DocumentationBase = documentationBase;
    }

    /// <summary>
    /// Gets the absolute URI under which the problem types are documented.
    /// </summary>
    public Uri DocumentationBase { get; }

    /// <summary>
    /// Gets the registered problem types by error code, for example to generate their documentation pages.
    /// </summary>
    public IReadOnlyDictionary<string, ProblemType> Entries => (IReadOnlyDictionary<string, ProblemType>?)_frozen ?? _entries.AsReadOnly();

    /// <summary>
    /// Registers the problem type of an error code. Its URI is the documentation base followed by the code.
    /// </summary>
    /// <param name="code">The stable error code, for example <c>Order.DuplicateNumber</c>.</param>
    /// <param name="title">The human-readable title of the problem type.</param>
    /// <param name="status">The HTTP status code the error produces.</param>
    /// <returns>The same catalog, for chaining.</returns>
    /// <exception cref="InvalidOperationException">The catalog is already in use.</exception>
    /// <exception cref="ArgumentException">The code is empty, is made only of dots, contains characters other than letters,
    /// digits, dot, hyphen and underscore, or is already registered.</exception>
    public ProblemTypeCatalog Add(string code, string title, int status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if (_frozen is not null)
        {
            throw new InvalidOperationException("The catalog cannot change after the application has started.");
        }

        // "." and ".." would resolve to the documentation base itself or to its parent.
        if (code.AsSpan().TrimStart('.').IsEmpty)
        {
            throw new ArgumentException("The code must contain at least one letter or digit.", nameof(code));
        }

        foreach (char character in code)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_')
            {
                throw new ArgumentException($"The code '{code}' contains characters that are not allowed in a URI segment.", nameof(code));
            }
        }

        Uri type = new(DocumentationBase, code);
        if (!_entries.TryAdd(code, new ProblemType(type, title, status)))
        {
            throw new ArgumentException($"The code '{code}' is already registered.", nameof(code));
        }

        return this;
    }

    /// <summary>
    /// Finds the problem type of an error code.
    /// </summary>
    /// <param name="code">The error code.</param>
    /// <param name="problemType">The problem type, when the code is registered.</param>
    /// <returns><see langword="true"/> when the code is registered.</returns>
    public bool TryGet(string code, [NotNullWhen(true)] out ProblemType? problemType) =>
        Entries.TryGetValue(code, out problemType);

    /// <summary>
    /// Makes the catalog read-only and optimized for lookups.
    /// </summary>
    internal void Freeze() => _frozen ??= _entries.ToFrozenDictionary(StringComparer.Ordinal);
}
