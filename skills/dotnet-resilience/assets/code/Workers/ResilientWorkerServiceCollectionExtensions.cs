using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MyApp.Resilience.Workers;

/// <summary>
/// Registers a <see cref="ResilientBackgroundService"/> and its health check.
/// </summary>
public static class ResilientWorkerServiceCollectionExtensions
{
    /// <summary>
    /// The tag of worker health checks. Map them to their own endpoint, never to liveness or readiness: restarting the
    /// instance or taking it out of the load balancer does not repair the dependency the worker waits for.
    /// </summary>
    public const string HealthCheckTag = "workers";

    /// <summary>
    /// Registers <typeparamref name="TWorker"/> as a singleton hosted service and a health check named after it that
    /// reports <see cref="HealthStatus.Degraded"/> once the worker has been failing for longer than
    /// <paramref name="degradedAfter"/>.
    /// </summary>
    /// <typeparam name="TWorker">The worker.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="degradedAfter">How long consecutive failures are tolerated; the default is 2 minutes.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddResilientWorker<TWorker>(this IServiceCollection services, TimeSpan? degradedAfter = null)
        where TWorker : ResilientBackgroundService
    {
        ArgumentNullException.ThrowIfNull(services);
        TimeSpan tolerance = degradedAfter ?? TimeSpan.FromMinutes(2);

        services.AddSingleton<TWorker>();
        services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<TWorker>());
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            typeof(TWorker).Name,
            serviceProvider => new WorkerHealthCheck(
                serviceProvider.GetRequiredService<TWorker>().Status,
                serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System,
                tolerance),
            failureStatus: HealthStatus.Degraded,
            tags: [HealthCheckTag]));
        return services;
    }

    private sealed class WorkerHealthCheck(WorkerStatus status, TimeProvider timeProvider, TimeSpan tolerance) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            HealthCheckResult result = status.FailingSince is { } since && timeProvider.GetUtcNow() - since > tolerance
                ? HealthCheckResult.Degraded($"Failing since {since:O} ({status.ConsecutiveFailures} consecutive failures).")
                : HealthCheckResult.Healthy();
            return Task.FromResult(result);
        }
    }
}
