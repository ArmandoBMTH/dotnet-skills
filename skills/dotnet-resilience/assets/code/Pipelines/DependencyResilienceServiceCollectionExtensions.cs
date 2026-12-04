using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;

namespace MyApp.Resilience.Pipelines;

/// <summary>
/// Registers named resilience pipelines for dependencies that are not called through <see cref="HttpClient"/>.
/// </summary>
public static class DependencyResilienceServiceCollectionExtensions
{
    /// <summary>
    /// Registers a pipeline named <paramref name="name"/>: total timeout, retries with exponential backoff and jitter,
    /// circuit breaker and attempt timeout, configured from <paramref name="configuration"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Inject it as <c>[FromKeyedServices("name")] ResiliencePipeline</c> or get it from
    /// <c>ResiliencePipelineProvider&lt;string&gt;</c>, and pass the token the pipeline gives to the operation:
    /// <c>await pipeline.ExecuteAsync(static async (state, token) =&gt; await state.SendAsync(token), sender, cancellationToken)</c>.
    /// </para>
    /// <para>
    /// Only exceptions accepted by <paramref name="isTransient"/> (and attempt timeouts) are retried and counted by the
    /// circuit breaker; anything else, cancellation included, passes through at once. When the circuit is open, calls
    /// fail immediately with <see cref="BrokenCircuitException"/>; a call that exceeds the total timeout fails with
    /// <see cref="TimeoutRejectedException"/>. Logs and the <c>Polly</c> meter report retries, timeouts and circuit
    /// changes with the pipeline name.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The pipeline name, also used for the named options and in telemetry.</param>
    /// <param name="configuration">The section with the <see cref="DependencyResilienceOptions"/>.</param>
    /// <param name="isTransient">Returns whether a failure is worth retrying (see <see cref="TransientFailures"/>).</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddDependencyResiliencePipeline(
        this IServiceCollection services,
        string name,
        IConfiguration configuration,
        Func<Exception, bool> isTransient)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(isTransient);

        services.AddOptions<DependencyResilienceOptions>(name).Bind(configuration).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DependencyResilienceOptions>, DependencyResilienceOptionsValidator>());

        services.AddResiliencePipeline(name, (builder, context) =>
        {
            DependencyResilienceOptions options = context.ServiceProvider
                .GetRequiredService<IOptionsMonitor<DependencyResilienceOptions>>()
                .Get(name);

            Func<RetryPredicateArguments<object>, ValueTask<bool>> shouldRetry = arguments =>
                ValueTask.FromResult(IsHandled(arguments.Outcome.Exception, isTransient));
            Func<CircuitBreakerPredicateArguments<object>, ValueTask<bool>> shouldCount = arguments =>
                ValueTask.FromResult(IsHandled(arguments.Outcome.Exception, isTransient));

            builder.AddTimeout(options.TotalTimeout);
            if (options.MaxRetryAttempts > 0)
            {
                builder.AddRetry(new RetryStrategyOptions
                {
                    ShouldHandle = shouldRetry,
                    MaxRetryAttempts = options.MaxRetryAttempts,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = options.RetryBaseDelay,
                    MaxDelay = options.RetryMaxDelay,
                });
            }

            builder
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    ShouldHandle = shouldCount,
                    FailureRatio = options.CircuitBreakerFailureRatio,
                    MinimumThroughput = options.CircuitBreakerMinimumThroughput,
                    SamplingDuration = options.CircuitBreakerSamplingDuration,
                    BreakDuration = options.CircuitBreakerBreakDuration,
                })
                .AddTimeout(options.AttemptTimeout);
        });
        return services;
    }

    private static bool IsHandled(Exception? exception, Func<Exception, bool> isTransient) => exception switch
    {
        null or OperationCanceledException => false,
        TimeoutRejectedException => true,
        _ => isTransient(exception),
    };
}
