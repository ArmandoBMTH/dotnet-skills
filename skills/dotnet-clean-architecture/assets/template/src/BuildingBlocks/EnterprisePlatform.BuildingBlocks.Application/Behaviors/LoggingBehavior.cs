using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using Microsoft.Extensions.Logging;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Logs the outcome of every command and query: debug on success, information with the error code on an expected
/// failure. Exceptions are left to the global exception handler, which logs them once.
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
/// <param name="logger">The logger.</param>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <inheritdoc />
    public async Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nextStep);
        Result<TResponse> result = await nextStep(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            BehaviorLog.Succeeded(logger, typeof(TRequest).Name);
        }
        else
        {
            BehaviorLog.Failed(logger, typeof(TRequest).Name, result.Error.Code);
        }

        return result;
    }
}
