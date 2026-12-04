namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;

/// <summary>
/// Declares the permission a command or query requires (<see cref="Behaviors.AuthorizationBehavior{TRequest, TResponse}"/>).
/// Every request declares one; a request open to any authenticated caller declares <see cref="Public"/> so the decision is
/// written down.
/// </summary>
public interface ISecuredRequest
{
    /// <summary>
    /// The permission value that skips the check.
    /// </summary>
    const string Public = "public";

    /// <summary>
    /// Gets the required permission.
    /// </summary>
    string RequiredPermission { get; }
}
