using Microsoft.Extensions.Options;

namespace MyApp.Resilience.Pipelines;

/// <summary>
/// Rejects settings that Polly refuses when the pipeline is built or that make retries useless, at startup.
/// </summary>
internal sealed class DependencyResilienceOptionsValidator : IValidateOptions<DependencyResilienceOptions>
{
    // The limits Polly enforces when the pipeline is built.
    private static readonly TimeSpan s_minimumTimeout = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan s_minimumCircuitDuration = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_maximumDuration = TimeSpan.FromDays(1);

    public ValidateOptionsResult Validate(string? name, DependencyResilienceOptions options)
    {
        List<string> failures = [];
        string prefix = $"Dependency pipeline '{name}':";

        if (options.AttemptTimeout < s_minimumTimeout || options.AttemptTimeout >= options.TotalTimeout || options.TotalTimeout > s_maximumDuration)
        {
            failures.Add($"{prefix} AttemptTimeout must be at least 10 ms and shorter than TotalTimeout, which must not exceed 1 day.");
        }

        if (options.MaxRetryAttempts is < 0 or > 10)
        {
            failures.Add($"{prefix} MaxRetryAttempts must be between 0 and 10.");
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

        if (options.CircuitBreakerSamplingDuration < s_minimumCircuitDuration || options.CircuitBreakerSamplingDuration > s_maximumDuration
            || options.CircuitBreakerBreakDuration < s_minimumCircuitDuration || options.CircuitBreakerBreakDuration > s_maximumDuration)
        {
            failures.Add($"{prefix} CircuitBreakerSamplingDuration and CircuitBreakerBreakDuration must be between 500 milliseconds and 1 day.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
