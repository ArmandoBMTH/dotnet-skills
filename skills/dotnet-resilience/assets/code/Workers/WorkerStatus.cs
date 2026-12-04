namespace MyApp.Resilience.Workers;

/// <summary>
/// The latest outcome of a <see cref="ResilientBackgroundService"/>, safe to read from other threads.
/// </summary>
public sealed class WorkerStatus
{
    private readonly Lock _gate = new();
    private DateTimeOffset? _lastSuccessAt;
    private DateTimeOffset? _failingSince;
    private int _consecutiveFailures;

    /// <summary>
    /// Gets when an iteration last completed without an exception, or <see langword="null"/> if none has.
    /// </summary>
    public DateTimeOffset? LastSuccessAt
    {
        get
        {
            lock (_gate)
            {
                return _lastSuccessAt;
            }
        }
    }

    /// <summary>
    /// Gets when the current run of failures started, or <see langword="null"/> when the last iteration succeeded.
    /// </summary>
    public DateTimeOffset? FailingSince
    {
        get
        {
            lock (_gate)
            {
                return _failingSince;
            }
        }
    }

    /// <summary>
    /// Gets the number of failed iterations since the last success.
    /// </summary>
    public int ConsecutiveFailures
    {
        get
        {
            lock (_gate)
            {
                return _consecutiveFailures;
            }
        }
    }

    internal void RecordSuccess(DateTimeOffset now)
    {
        lock (_gate)
        {
            _lastSuccessAt = now;
            _failingSince = null;
            _consecutiveFailures = 0;
        }
    }

    internal void RecordFailure(DateTimeOffset now)
    {
        lock (_gate)
        {
            _failingSince ??= now;
            _consecutiveFailures++;
        }
    }
}
