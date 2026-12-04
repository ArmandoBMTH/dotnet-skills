using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Logs requests slower than <see cref="PerformanceBehaviorOptions.SlowRequestThreshold"/>. Durations for dashboards come
/// from traces and metrics (<c>dotnet-opentelemetry</c>); this log points at the request type to look at.
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
/// <param name="timeProvider">The clock.</param>
/// <param name="options">The threshold.</param>
/// <param name="logger">The logger.</param>
public sealed class PerformanceBehavior<TRequest, TResponse>(
    TimeProvider timeProvider,
    IOptions<PerformanceBehaviorOptions> options,
    ILogger<PerformanceBehavior<TRequest, TResponse>> logger) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <inheritdoc />
    public async Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nextStep);
        long start = timeProvider.GetTimestamp();
        Result<TResponse> result = await nextStep(cancellationToken).ConfigureAwait(false);
        TimeSpan elapsed = timeProvider.GetElapsedTime(start);
        TimeSpan threshold = options.Value.SlowRequestThreshold;
        if (elapsed > threshold)
        {
            BehaviorLog.Slow(logger, typeof(TRequest).Name, elapsed.TotalMilliseconds, threshold.TotalMilliseconds);
        }

        return result;
    }
}
