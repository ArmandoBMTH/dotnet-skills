namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;

/// <summary>
/// Decides whether the current caller holds a permission. Implemented by the presentation or identity infrastructure from
/// the token (permissions claim) or a permission store; it fails closed.
/// </summary>
public interface IPermissionChecker
{
    /// <summary>
    /// Checks a permission of the current caller.
    /// </summary>
    /// <param name="permission">The permission, for example <c>create:orders</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when the caller holds it.</returns>
    Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken = default);
}
