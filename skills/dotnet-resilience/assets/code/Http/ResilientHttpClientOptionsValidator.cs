using Microsoft.Extensions.Options;

namespace MyApp.Resilience.Http;

/// <summary>
/// Rejects settings that would fail at the first request or make the retries useless, so the application fails at
/// startup instead (registered with <c>ValidateOnStart</c>).
/// </summary>
internal sealed class ResilientHttpClientOptionsValidator : IValidateOptions<ResilientHttpClientOptions>
{
    // The limits Polly and the standard handler enforce when the pipeline is built.
    private static readonly TimeSpan s_minimumTimeout = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan s_maximumDuration = TimeSpan.FromDays(1);

    public ValidateOptionsResult Validate(string? name, ResilientHttpClientOptions options)
    {
        List<string> failures = [];
        string prefix = $"Outbound HTTP dependency '{name}':";

        if (options.BaseAddress is not { IsAbsoluteUri: true })
        {
            failures.Add($"{prefix} BaseAddress must be an absolute URI.");
        }

        if (options.AttemptTimeout < s_minimumTimeout || options.AttemptTimeout >= options.TotalTimeout || options.TotalTimeout > s_maximumDuration)
        {
            failures.Add($"{prefix} AttemptTimeout must be at least 10 ms and shorter than TotalTimeout, which must not exceed 1 day.");
        }

        if (options.MaxRetryAttempts is < 0 or > 10)
        {
            failures.Add($"{prefix} MaxRetryAttempts must be between 0 and 10; more retries multiply the load on a failing dependency.");
        }

        if (options.RetryBaseDelay <= TimeSpan.Zero || options.RetryMaxDelay < options.RetryBaseDelay)
        {
            failures.Add($"{prefix} RetryBaseDelay must be positive and not longer than RetryMaxDelay.");
        }

        if (options.CircuitBreakerFailureRatio is < 0.01 or > 1.0)
        {
            failures.Add($"{prefix} CircuitBreakerFailureRatio must be between 0.01 and 1.");
        }

        if (options.CircuitBreakerMinimumThroughput < 2)
        {
            failures.Add($"{prefix} CircuitBreakerMinimumThroughput must be at least 2.");
        }

        // The standard handler refuses a sampling window shorter than two attempt timeouts at the first request.
        if (options.CircuitBreakerSamplingDuration < options.AttemptTimeout * 2)
        {
            failures.Add($"{prefix} CircuitBreakerSamplingDuration must be at least twice AttemptTimeout.");
        }

        if (options.CircuitBreakerBreakDuration < TimeSpan.FromMilliseconds(500)
            || options.CircuitBreakerBreakDuration > s_maximumDuration
            || options.CircuitBreakerSamplingDuration > s_maximumDuration)
        {
            failures.Add($"{prefix} CircuitBreakerBreakDuration must be between 500 milliseconds and 1 day, and CircuitBreakerSamplingDuration at most 1 day.");
        }

        if (options.MaxConcurrentRequests < 1)
        {
            failures.Add($"{prefix} MaxConcurrentRequests must be at least 1.");
        }

        if (options.ConnectTimeout <= TimeSpan.Zero || options.ConnectTimeout > options.AttemptTimeout)
        {
            failures.Add($"{prefix} ConnectTimeout must be positive and not longer than AttemptTimeout.");
        }

        if (options.PooledConnectionLifetime <= TimeSpan.Zero)
        {
            failures.Add($"{prefix} PooledConnectionLifetime must be positive.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
