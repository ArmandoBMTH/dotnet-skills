namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

/// <summary>
/// The rest of the pipeline: the next behavior, or the handler.
/// </summary>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
/// <param name="cancellationToken">A token to cancel the operation.</param>
/// <returns>The result of the rest of the pipeline.</returns>
public delegate Task<Result<TResponse>> RequestPipelineStep<TResponse>(CancellationToken cancellationToken);

/// <summary>
/// A cross-cutting step that the dispatcher runs around every command and query handler, in registration order (the first
/// registered is the outermost). One class serves commands and queries; a behavior that applies to some requests only
/// checks a marker interface such as <see cref="ICommand{TResponse}"/>.
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
public interface IPipelineBehavior<in TRequest, TResponse>
    where TRequest : notnull
{
    /// <summary>
    /// Runs the step.
    /// </summary>
    /// <param name="request">The command or query.</param>
    /// <param name="nextStep">The rest of the pipeline; call it once, or return without calling it to stop the request.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The result.</returns>
    Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken);
}
