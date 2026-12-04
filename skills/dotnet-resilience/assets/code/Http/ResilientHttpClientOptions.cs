namespace MyApp.Resilience.Http;

/// <summary>
/// Resilience settings of one outbound HTTP dependency, bound from configuration (for example
/// <c>Dependencies:Inventory</c>) by <see cref="ResilientHttpClientServiceCollectionExtensions.AddResilientHttpClient{TClient, TImplementation}"/>.
/// </summary>
/// <remarks>
/// The defaults suit an internal service that answers in well under a second. Derive the timeouts from the latency budget
/// of the caller: <see cref="TotalTimeout"/> must end before the caller gives up, or the retries are wasted work.
/// </remarks>
public sealed class ResilientHttpClientOptions
{
    /// <summary>
    /// Gets or sets the absolute base address of the dependency, for example <c>https://inventory.internal.example/</c>.
    /// </summary>
    public Uri? BaseAddress { get; set; }

    /// <summary>
    /// Gets or sets the limit for one attempt, from sending the request to reading the response headers. The default is
    /// 5 seconds.
    /// </summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the limit for the whole call, retries and their delays included. The default is 15 seconds.
    /// </summary>
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Gets or sets the number of retries after the first attempt, from 0 to 10. The default is 2.
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 2;

    /// <summary>
    /// Gets or sets the base delay of the exponential backoff with jitter. The default is 500 milliseconds.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Gets or sets the longest delay before a retry. A response whose <c>Retry-After</c> asks for a longer wait is not
    /// retried: it is returned to the caller, which can pass the wait on. The default is 5 seconds.
    /// </summary>
    public TimeSpan RetryMaxDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the fraction of failed attempts, from 0.01 to 1, that opens the circuit. The default is 0.5.
    /// </summary>
    public double CircuitBreakerFailureRatio { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the number of attempts the sampling window needs before the circuit can open (at least 2). The
    /// default is 20; the library's 100 never opens the circuit of a dependency called less often than that.
    /// </summary>
    public int CircuitBreakerMinimumThroughput { get; set; } = 20;

    /// <summary>
    /// Gets or sets the window in which failures are counted. It must be at least twice <see cref="AttemptTimeout"/>.
    /// The default is 30 seconds.
    /// </summary>
    public TimeSpan CircuitBreakerSamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets how long the circuit stays open before one probe request is let through. The default is 5 seconds.
    /// </summary>
    public TimeSpan CircuitBreakerBreakDuration { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the most requests in flight to the dependency from this process (bulkhead); further requests fail at
    /// once instead of queuing. Size it from what the dependency can serve. The default is 100.
    /// </summary>
    public int MaxConcurrentRequests { get; set; } = 100;

    /// <summary>
    /// Gets or sets the limit for opening a TCP and TLS connection; the socket handler waits forever by default. It must
    /// not exceed <see cref="AttemptTimeout"/>. The default is 3 seconds.
    /// </summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Gets or sets how long a pooled connection is reused, so DNS changes (failover, blue-green deployments) are picked
    /// up. The default is 5 minutes.
    /// </summary>
    public TimeSpan PooledConnectionLifetime { get; set; } = TimeSpan.FromMinutes(5);
}
