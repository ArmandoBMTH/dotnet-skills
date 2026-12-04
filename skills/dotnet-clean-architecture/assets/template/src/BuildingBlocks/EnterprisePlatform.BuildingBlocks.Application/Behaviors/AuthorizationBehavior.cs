using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Checks the permission each request declares through <see cref="ISecuredRequest"/>, before validation, so a caller
/// without permission does not learn which values are valid (the order of <c>dotnet-owasp-security</c>). Endpoint
/// policies stay the first line. Requests that do not come from HTTP (consumers, workflows, jobs) have no user: they run
/// inside <see cref="SystemExecution.Begin"/>, which accepts the declared permission.
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
/// <param name="permissions">The permission checker.</param>
public sealed class AuthorizationBehavior<TRequest, TResponse>(IPermissionChecker permissions) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly Error s_forbidden = Error.Forbidden("Authorization.Forbidden", "Insufficient permission.");

    /// <inheritdoc />
    public async Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nextStep);

        // A request without a declared permission is a programming error: fail closed, so the gap shows up in tests.
        if (request is not ISecuredRequest secured)
        {
            throw new InvalidOperationException($"{typeof(TRequest).Name} does not declare a required permission (ISecuredRequest).");
        }

        if (secured.RequiredPermission != ISecuredRequest.Public
            && !SystemExecution.IsActive
            && !await permissions.HasPermissionAsync(secured.RequiredPermission, cancellationToken).ConfigureAwait(false))
        {
            return s_forbidden;
        }

        return await nextStep(cancellationToken).ConfigureAwait(false);
    }
}
