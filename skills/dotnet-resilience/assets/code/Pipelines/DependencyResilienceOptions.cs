namespace MyApp.Resilience.Pipelines;

/// <summary>
/// Resilience settings of a dependency that is not called through <see cref="HttpClient"/> (an SDK, a broker client, a
/// mail server, Valkey commands), bound by
/// <see cref="DependencyResilienceServiceCollectionExtensions.AddDependencyResiliencePipeline"/>.
/// </summary>
public sealed class DependencyResilienceOptions
{
    /// <summary>
    /// Gets or sets the limit for one attempt. The operation must observe the cancellation token it receives. The
    /// default is 3 seconds.
    /// </summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Gets or sets the limit for the whole call, retries and delays included. The default is 10 seconds.
    /// </summary>
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the number of retries after the first attempt, from 0 to 10. Retry only operations that are safe to
    /// repeat. The default is 2.
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 2;

    /// <summary>
    /// Gets or sets the base delay of the exponential backoff with jitter. The default is 200 milliseconds.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Gets or sets the longest delay before a retry. The default is 2 seconds.
    /// </summary>
    public TimeSpan RetryMaxDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the fraction of failed attempts, from 0.01 to 1, that opens the circuit. The default is 0.5.
    /// </summary>
    public double CircuitBreakerFailureRatio { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the attempts needed in the sampling window before the circuit can open (at least 2). The default is
    /// 20.
    /// </summary>
    public int CircuitBreakerMinimumThroughput { get; set; } = 20;

    /// <summary>
    /// Gets or sets the window in which failures are counted (at least 500 milliseconds). The default is 30 seconds.
    /// </summary>
    public TimeSpan CircuitBreakerSamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets how long the circuit stays open before one probe is let through (at least 500 milliseconds). The
    /// default is 5 seconds.
    /// </summary>
    public TimeSpan CircuitBreakerBreakDuration { get; set; } = TimeSpan.FromSeconds(5);
}
