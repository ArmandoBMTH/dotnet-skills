using System.Diagnostics;

namespace MyApp.Testing;

/// <summary>
/// Retries an assertion until it passes or a timeout expires, for effects that happen asynchronously
/// (a background worker, an outbox dispatcher, a message consumer) and cannot be awaited directly.
/// </summary>
/// <remarks>
/// Use it instead of a fixed <c>Task.Delay</c>: it returns as soon as the condition holds and fails with
/// the last assertion error. When the delay comes from the application's clock, advance a
/// <c>FakeTimeProvider</c> instead of waiting.
/// </remarks>
public static class Eventually
{
    private static readonly TimeSpan s_maxInterval = TimeSpan.FromSeconds(1);

    /// <summary>Runs the assertion until it does not throw, or rethrows its last failure after the timeout.</summary>
    /// <param name="assertion">Assertion that throws while the expected state is not reached.</param>
    /// <param name="timeout">Maximum time to wait; 5 seconds by default.</param>
    /// <param name="cancellationToken">Token to stop waiting, such as <c>TestContext.Current.CancellationToken</c>.</param>
    /// <returns>A task that completes when the assertion passes.</returns>
    public static async Task AssertAsync(Func<Task> assertion, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assertion);
        TimeSpan limit = timeout ?? TimeSpan.FromSeconds(5);
        TimeSpan interval = TimeSpan.FromMilliseconds(20);
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                await assertion();
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException && Stopwatch.GetElapsedTime(start) < limit)
            {
                // Not there yet: wait and retry. After the timeout the filter is false and the failure propagates.
            }

            // audit-tests: ignore TS004 (the polling interval of the helper itself)
            await Task.Delay(interval, cancellationToken);
            interval = TimeSpan.FromTicks(Math.Min(interval.Ticks * 2, s_maxInterval.Ticks));
        }
    }

    /// <summary>Runs a synchronous assertion until it does not throw, or rethrows its last failure after the timeout.</summary>
    /// <param name="assertion">Assertion that throws while the expected state is not reached.</param>
    /// <param name="timeout">Maximum time to wait; 5 seconds by default.</param>
    /// <param name="cancellationToken">Token to stop waiting.</param>
    /// <returns>A task that completes when the assertion passes.</returns>
    public static Task AssertAsync(Action assertion, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assertion);
        return AssertAsync(() =>
        {
            assertion();
            return Task.CompletedTask;
        }, timeout, cancellationToken);
    }
}
