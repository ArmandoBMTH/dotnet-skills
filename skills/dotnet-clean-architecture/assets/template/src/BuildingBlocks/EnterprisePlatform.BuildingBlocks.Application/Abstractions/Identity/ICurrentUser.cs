namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;

/// <summary>
/// The caller of the current request or message, read from the validated token by the presentation layer. Use cases never
/// read HTTP headers or claims directly.
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// Gets a value indicating whether a user or machine was authenticated.
    /// </summary>
    bool IsAuthenticated { get; }

    /// <summary>
    /// Gets the stable identifier of the caller (the token's <c>sub</c>), or <see langword="null"/> when anonymous.
    /// </summary>
    string? Id { get; }
}
