using System.Security.Cryptography;

namespace MyApp.Resilience.Workers;

/// <summary>
/// A background worker that keeps running through failures of its dependencies: each failed iteration is logged and
/// followed by an exponential backoff with jitter, instead of an exception that stops the host.
/// </summary>
/// <remarks>
/// <para>
/// Since .NET 6 an exception that escapes <see cref="BackgroundService.ExecuteAsync"/> stops the whole application
/// (<c>BackgroundServiceExceptionBehavior.StopHost</c>), and a restart does not bring a database or broker back. This
/// base class catches the failure of one iteration, waits (1 s, 2 s, 4 s … up to <see cref="MaxBackoff"/>, each between
/// half and all of that value) and tries again; the first success resets the backoff.
/// </para>
/// <para>
/// Register it with <see cref="ResilientWorkerServiceCollectionExtensions.AddResilientWorker{TWorker}"/>, which also
/// exposes <see cref="Status"/> as a health check.
/// </para>
/// </remarks>
/// <param name="timeProvider">The clock for the delays (a fake one in tests).</param>
/// <param name="logger">The logger of the derived worker.</param>
public abstract partial class ResilientBackgroundService(TimeProvider timeProvider, ILogger logger) : BackgroundService
{
    /// <summary>
    /// Gets the state of the worker for health checks and diagnostics.
    /// </summary>
    public WorkerStatus Status { get; } = new();

    /// <summary>
    /// Gets the clock of the worker, for timestamps in derived classes.
    /// </summary>
    protected TimeProvider TimeProvider { get; } = timeProvider;

    /// <summary>
    /// Gets the wait after an iteration that found nothing to do. The default is 5 seconds.
    /// </summary>
    protected virtual TimeSpan IdleDelay => TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets the backoff after the first consecutive failure. The default is 1 second.
    /// </summary>
    protected virtual TimeSpan MinBackoff => TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets the longest backoff between failed iterations. The default is 1 minute.
    /// </summary>
    protected virtual TimeSpan MaxBackoff => TimeSpan.FromMinutes(1);

    /// <summary>
    /// Runs one iteration: claims and processes a batch of work.
    /// </summary>
    /// <param name="stoppingToken">Signaled when the host stops; pass it to every call.</param>
    /// <returns><see langword="true"/> when work was done and the next iteration should start at once;
    /// <see langword="false"/> to wait <see cref="IdleDelay"/>.</returns>
    protected abstract Task<bool> ExecuteOnceAsync(CancellationToken stoppingToken);

    /// <inheritdoc />
    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        int consecutiveFailures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                bool workDone = await ExecuteOnceAsync(stoppingToken).ConfigureAwait(false);
                consecutiveFailures = 0;
                Status.RecordSuccess(TimeProvider.GetUtcNow());
                if (workDone)
                {
                    continue;
                }

                delay = IdleDelay;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                consecutiveFailures++;
                Status.RecordFailure(TimeProvider.GetUtcNow());
                delay = Backoff(consecutiveFailures);
                LogIterationFailed(logger, GetType().Name, consecutiveFailures, delay.TotalMilliseconds, exception);
            }

            try
            {
                await Task.Delay(delay, TimeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private TimeSpan Backoff(int consecutiveFailures)
    {
        // Exponential growth capped at MaxBackoff, then "equal jitter" (half fixed, half random) so instances that failed
        // together do not retry together.
        double exponential = MinBackoff.TotalMilliseconds * Math.Pow(2, Math.Min(consecutiveFailures - 1, 30));
        double capped = Math.Min(exponential, MaxBackoff.TotalMilliseconds);
        // Jitter needs spread, not unpredictability; RandomNumberGenerator keeps CA5394 (an error under the security
        // baseline of dotnet-owasp-security) from flagging Random.
        return TimeSpan.FromMilliseconds((capped / 2) + (RandomNumberGenerator.GetInt32(0, 1001) / 1000.0 * capped / 2));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Worker {Worker} failed {ConsecutiveFailures} time(s) in a row; next attempt in {DelayMilliseconds} ms")]
    private static partial void LogIterationFailed(ILogger logger, string worker, int consecutiveFailures, double delayMilliseconds, Exception exception);
}
