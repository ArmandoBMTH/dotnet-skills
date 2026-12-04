using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using EnterprisePlatform.BuildingBlocks.Application.Validation;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Runs every <see cref="IValidator{T}"/> of the request and returns all their errors at once, without calling the
/// handler. Validation here covers the request's shape and simple rules; rules that need state stay in the domain.
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
/// <param name="validators">The validators of the request.</param>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <inheritdoc />
    public Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nextStep);
        List<Error>? errors = null;
        foreach (IValidator<TRequest> validator in validators)
        {
            Result result = validator.Validate(request);
            if (result.IsFailure)
            {
                (errors ??= []).AddRange(result.Errors);
            }
        }

        return errors is null ? nextStep(cancellationToken) : Task.FromResult(Result<TResponse>.Failure(errors));
    }
}
