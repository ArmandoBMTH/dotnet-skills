namespace MyApp.Results;

/// <summary>
/// Specifies the category of an <see cref="Error"/>, which decides the HTTP status code and how each
/// layer handles the error.
/// </summary>
/// <remarks>
/// Do not add a category per concrete error; the detail goes in <see cref="Error.Code"/>.
/// </remarks>
public enum ErrorType
{
    /// <summary>
    /// A business rule was violated (HTTP 422).
    /// </summary>
    Failure,

    /// <summary>
    /// The input data is invalid (HTTP 400).
    /// </summary>
    Validation,

    /// <summary>
    /// The resource does not exist or is not visible to the user (HTTP 404).
    /// </summary>
    NotFound,

    /// <summary>
    /// The state is incompatible: a duplicate, a concurrency conflict or an invalid transition (HTTP 409).
    /// </summary>
    Conflict,

    /// <summary>
    /// Authentication is missing (HTTP 401).
    /// </summary>
    Unauthorized,

    /// <summary>
    /// The user is authenticated but lacks permission (HTTP 403).
    /// </summary>
    Forbidden,

    /// <summary>
    /// An unexpected failure that was already logged; its detail is never exposed (HTTP 500).
    /// </summary>
    Unexpected,
}
