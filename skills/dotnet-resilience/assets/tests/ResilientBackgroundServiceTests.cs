using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyApp.Resilience.Workers;

namespace MyApp.Resilience.Tests;

/// <summary>
/// A worker keeps running through failures, backs off exponentially with jitter, resets after a success, reports its
/// state as a health check and stops promptly.
/// </summary>
public sealed class ResilientBackgroundServiceTests
{
    private readonly ObservedTimeProvider _time = new(new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public async Task ExecuteAsync_IterationsFail_KeepsRunningAndDoublesTheBackoff()
    {
        ScriptedWorker worker = new(_time, FailAsync, FailAsync, FailAsync, IdleAsync);
        await worker.StartAsync(TestContext.Current.CancellationToken);

        await AdvanceUntilAsync(() => worker.Starts.Count == 4);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        TimeSpan[] delays = Delays(worker);
        Assert.InRange(delays[0], TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1));
        Assert.InRange(delays[1], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        Assert.InRange(delays[2], TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4));
        Assert.Equal(0, worker.Status.ConsecutiveFailures);
    }

    [Fact]
    public async Task ExecuteAsync_SuccessAfterFailures_ResetsTheBackoff()
    {
        ScriptedWorker worker = new(_time, FailAsync, FailAsync, IdleAsync, FailAsync, IdleAsync);
        await worker.StartAsync(TestContext.Current.CancellationToken);

        await AdvanceUntilAsync(() => worker.Starts.Count == 5);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        // After the idle wait (5 s), the next failure waits the first backoff again.
        TimeSpan[] delays = Delays(worker);
        Assert.Equal(TimeSpan.FromSeconds(5), delays[2]);
        Assert.InRange(delays[3], TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task ExecuteAsync_WorkDone_StartsTheNextIterationWithoutWaiting()
    {
        ScriptedWorker worker = new(_time, WorkAsync, WorkAsync, IdleAsync);
        await worker.StartAsync(TestContext.Current.CancellationToken);

        await AdvanceUntilAsync(() => worker.Starts.Count == 3);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        Assert.All(Delays(worker), delay => Assert.Equal(TimeSpan.Zero, delay));
    }

    [Fact]
    public async Task HealthCheck_FailingLongerThanTolerated_ReportsDegraded()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(new ScriptedWorker.Script(Enumerable.Repeat<Func<Task<bool>>>(FailAsync, 100)));
        services.AddResilientWorker<ScriptedWorker>(degradedAfter: TimeSpan.FromMinutes(2));
        await using ServiceProvider provider = services.BuildServiceProvider();
        ScriptedWorker worker = provider.GetRequiredService<ScriptedWorker>();
        HealthCheckService health = provider.GetRequiredService<HealthCheckService>();

        await worker.StartAsync(TestContext.Current.CancellationToken);
        await AdvanceUntilAsync(() => worker.Starts.Count >= 2);
        HealthReport early = await health.CheckHealthAsync(TestContext.Current.CancellationToken);
        await AdvanceUntilAsync(() => _time.GetUtcNow() - worker.Starts.First() > TimeSpan.FromMinutes(3));
        HealthReport late = await health.CheckHealthAsync(TestContext.Current.CancellationToken);
        await worker.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, early.Status);
        Assert.Equal(HealthStatus.Degraded, late.Status);
        Assert.Contains(ResilientWorkerServiceCollectionExtensions.HealthCheckTag, late.Entries[nameof(ScriptedWorker)].Tags);
    }

    [Fact]
    public async Task StopAsync_WhileBackingOff_ReturnsPromptly()
    {
        ScriptedWorker worker = new(_time, FailAsync);
        await worker.StartAsync(TestContext.Current.CancellationToken);
        await AdvanceUntilAsync(() => worker.Status.ConsecutiveFailures == 1);

        Task stopping = worker.StopAsync(TestContext.Current.CancellationToken);

        // audit-tests: ignore TS004 (an upper bound for the stop, not a wait for it).
        Assert.Same(stopping, await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)));
    }

    private static Task<bool> FailAsync() => throw new TimeoutException("Simulated dependency timeout.");

    private static Task<bool> IdleAsync() => Task.FromResult(false);

    private static Task<bool> WorkAsync() => Task.FromResult(true);

    private static TimeSpan[] Delays(ScriptedWorker worker)
    {
        DateTimeOffset[] starts = [.. worker.Starts];
        return [.. starts.Zip(starts.Skip(1), (previous, next) => next - previous)];
    }

    // Moves the fake clock in 50 ms steps, only while the worker waits on a timer, so every iteration starts at the
    // fake time its delay ended (rounded up to the step) instead of at a time that raced ahead of it.
    private async Task AdvanceUntilAsync(Func<bool> condition)
    {
        for (int waits = 0; waits < 20_000 && !condition();)
        {
            if (_time.PendingTimers > 0)
            {
                _time.Fake.Advance(TimeSpan.FromMilliseconds(50));
            }
            else
            {
                // audit-tests: ignore TS004 (gives the worker's continuation a chance to run on the thread pool).
                await Task.Delay(1, TestContext.Current.CancellationToken);
                waits++;
            }
        }

        Assert.True(condition(), "The worker did not reach the expected state.");
    }

    // Counts the timers the worker creates and those that fired, to know when it is waiting.
    private sealed class ObservedTimeProvider(FakeTimeProvider fake) : TimeProvider
    {
        private int _created;
        private int _fired;

        public FakeTimeProvider Fake => fake;

        public int PendingTimers => Volatile.Read(ref _created) - Volatile.Read(ref _fired);

        public override DateTimeOffset GetUtcNow() => fake.GetUtcNow();

        public override long GetTimestamp() => fake.GetTimestamp();

        public override long TimestampFrequency => fake.TimestampFrequency;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Increment(ref _created);
            return fake.CreateTimer(
                timerState =>
                {
                    Interlocked.Increment(ref _fired);
                    callback(timerState);
                },
                state,
                dueTime,
                period);
        }
    }

    private sealed class ScriptedWorker(TimeProvider timeProvider, ScriptedWorker.Script script, ILogger<ScriptedWorker>? logger = null)
        : ResilientBackgroundService(timeProvider, logger ?? NullLogger<ScriptedWorker>.Instance)
    {
        private readonly ConcurrentQueue<Func<Task<bool>>> _steps = new(script.Steps);

        public ScriptedWorker(TimeProvider timeProvider, params Func<Task<bool>>[] steps)
            : this(timeProvider, new Script(steps))
        {
        }

        public ConcurrentQueue<DateTimeOffset> Starts { get; } = new();

        protected override async Task<bool> ExecuteOnceAsync(CancellationToken stoppingToken)
        {
            Starts.Enqueue(TimeProvider.GetUtcNow());
            if (_steps.TryDequeue(out Func<Task<bool>>? step))
            {
                return await step();
            }

            // The script is over: wait for the stop. audit-tests: ignore TS004 (waits for cancellation, never elapses).
            await Task.Delay(Timeout.Infinite, stoppingToken);
            return false;
        }

        public sealed record Script(IEnumerable<Func<Task<bool>>> Steps);
    }
}
