using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace MyApp.Resilience.Http;

/// <summary>
/// Registers typed <see cref="HttpClient"/>s for outbound dependencies with one standard resilience pipeline each.
/// </summary>
public static class ResilientHttpClientServiceCollectionExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TClient"/> as a typed client of the dependency described by
    /// <paramref name="configuration"/>, with the standard resilience handler configured from
    /// <see cref="ResilientHttpClientOptions"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pipeline, from the outside in: concurrency limit, total timeout, retries with exponential backoff and jitter,
    /// circuit breaker, attempt timeout. Retries cover 5xx, 408, 429, <see cref="HttpRequestException"/> and attempt
    /// timeouts, and only for requests that <see cref="IdempotentRequests.CanRetry"/> accepts; a <c>Retry-After</c> longer
    /// than <see cref="ResilientHttpClientOptions.RetryMaxDelay"/> ends the retries and returns that response.
    /// </para>
    /// <para>
    /// The options and the client are named after the simple name of <typeparamref name="TClient"/> (two contracts with
    /// the same name in different namespaces would share them) and validated at startup. <see cref="HttpClient.Timeout"/>
    /// is set one second above the total timeout as a backstop, and the socket handler gets a connect timeout and a
    /// pooled connection lifetime. Add no other resilience handler to the returned builder: stacked pipelines multiply
    /// the retries.
    /// </para>
    /// </remarks>
    /// <typeparam name="TClient">The client contract that consumers inject.</typeparam>
    /// <typeparam name="TImplementation">The implementation that receives the configured <see cref="HttpClient"/>.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The section with the <see cref="ResilientHttpClientOptions"/> of this dependency.</param>
    /// <returns>The client builder, to add handlers such as authentication (they run outside the resilience pipeline).</returns>
    public static IHttpClientBuilder AddResilientHttpClient<TClient, TImplementation>(
        this IServiceCollection services,
        IConfiguration configuration)
        where TClient : class
        where TImplementation : class, TClient
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        string name = typeof(TClient).Name;
        services.AddOptions<ResilientHttpClientOptions>(name).Bind(configuration).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ResilientHttpClientOptions>, ResilientHttpClientOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);

        IHttpClientBuilder builder = services
            .AddHttpClient<TClient, TImplementation>(name, (serviceProvider, client) =>
            {
                ResilientHttpClientOptions options = Get(serviceProvider, name);
                client.BaseAddress = options.BaseAddress;
                client.Timeout = options.TotalTimeout + TimeSpan.FromSeconds(1);
            })
            .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
            {
                ResilientHttpClientOptions options = Get(serviceProvider, name);
                return new SocketsHttpHandler
                {
                    ConnectTimeout = options.ConnectTimeout,
                    PooledConnectionLifetime = options.PooledConnectionLifetime,
                };
            });

        builder.AddStandardResilienceHandler().Configure((resilience, serviceProvider) =>
        {
            ResilientHttpClientOptions options = Get(serviceProvider, name);
            TimeProvider timeProvider = serviceProvider.GetRequiredService<TimeProvider>();

            resilience.RateLimiter.DefaultRateLimiterOptions = new ConcurrencyLimiterOptions
            {
                PermitLimit = options.MaxConcurrentRequests,
                QueueLimit = 0,
            };
            resilience.TotalRequestTimeout.Timeout = options.TotalTimeout;
            resilience.AttemptTimeout.Timeout = options.AttemptTimeout;

            // Polly requires at least one retry; with 0 configured, the predicate below declines every retry.
            resilience.Retry.MaxRetryAttempts = Math.Max(1, options.MaxRetryAttempts);
            resilience.Retry.BackoffType = DelayBackoffType.Exponential;
            resilience.Retry.UseJitter = true;
            resilience.Retry.Delay = options.RetryBaseDelay;
            resilience.Retry.MaxDelay = options.RetryMaxDelay;
            resilience.Retry.ShouldHandle = arguments => ValueTask.FromResult(
                options.MaxRetryAttempts > 0
                && ShouldRetry(arguments.Outcome, arguments.Context, options.RetryMaxDelay, timeProvider));

            resilience.CircuitBreaker.FailureRatio = options.CircuitBreakerFailureRatio;
            resilience.CircuitBreaker.MinimumThroughput = options.CircuitBreakerMinimumThroughput;
            resilience.CircuitBreaker.SamplingDuration = options.CircuitBreakerSamplingDuration;
            resilience.CircuitBreaker.BreakDuration = options.CircuitBreakerBreakDuration;
        });

        return builder;
    }

    private static ResilientHttpClientOptions Get(IServiceProvider serviceProvider, string name) =>
        serviceProvider.GetRequiredService<IOptionsMonitor<ResilientHttpClientOptions>>().Get(name);

    private static bool ShouldRetry(
        Outcome<HttpResponseMessage> outcome,
        ResilienceContext context,
        TimeSpan maxDelay,
        TimeProvider timeProvider)
    {
        if (!HttpClientResiliencePredicates.IsTransient(outcome))
        {
            return false;
        }

        if (context.GetRequestMessage() is not { } request || !IdempotentRequests.CanRetry(request))
        {
            return false;
        }

        // Waiting longer than the budget allows only to be cut by the total timeout wastes the caller's time; the
        // response with its Retry-After is more useful to the caller.
        return outcome.Result?.Headers.RetryAfter is not { } retryAfter
            || RequestedDelay(retryAfter, timeProvider) <= maxDelay;
    }

    private static TimeSpan RequestedDelay(RetryConditionHeaderValue retryAfter, TimeProvider timeProvider) =>
        retryAfter.Delta ?? (retryAfter.Date is { } date ? date - timeProvider.GetUtcNow() : TimeSpan.Zero);
}
