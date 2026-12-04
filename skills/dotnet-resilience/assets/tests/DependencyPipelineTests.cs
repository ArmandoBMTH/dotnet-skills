using System.Data.Common;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Resilience.Pipelines;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace MyApp.Resilience.Tests;

/// <summary>
/// Pipelines for dependencies without <see cref="HttpClient"/>: what is retried, timeouts, the circuit breaker, and the
/// transient-failure classification.
/// </summary>
public sealed class DependencyPipelineTests
{
    private const string Name = "mail";

    [Fact]
    public async Task Execute_TransientFailureThenSuccess_Retries()
    {
        ResiliencePipeline pipeline = Build();
        int attempts = 0;

        string result = await pipeline.ExecuteAsync(
            _ => ++attempts < 3 ? throw new SocketException((int)SocketError.ConnectionRefused) : ValueTask.FromResult("sent"),
            TestContext.Current.CancellationToken);

        Assert.Equal(("sent", 3), (result, attempts));
    }

    [Fact]
    public async Task Execute_PermanentFailure_IsNotRetried()
    {
        ResiliencePipeline pipeline = Build();
        int attempts = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync(
            _ =>
            {
                attempts++;
                throw new InvalidOperationException("Rejected recipient.");
            },
            TestContext.Current.CancellationToken));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task Execute_CallerCancels_StopsWithoutRetrying()
    {
        ResiliencePipeline pipeline = Build();
        using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int attempts = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pipeline.ExecuteAsync(
            async token =>
            {
                attempts++;
                await caller.CancelAsync();
                // audit-tests: ignore TS004 (a long operation that the caller cancels).
                await Task.Delay(TimeSpan.FromSeconds(5), token);
            },
            caller.Token));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task Execute_OperationIgnoresTheTimeout_TokenItReceivesIsCanceledAndAttemptIsRetried()
    {
        ResiliencePipeline pipeline = Build(new() { ["AttemptTimeout"] = "00:00:00.200", ["MaxRetryAttempts"] = "1" });
        int attempts = 0;

        await Assert.ThrowsAsync<TimeoutRejectedException>(async () => await pipeline.ExecuteAsync(
            async token =>
            {
                attempts++;
                // audit-tests: ignore TS004 (a hung operation that only the timeout can stop).
                await Task.Delay(TimeSpan.FromSeconds(5), token);
            },
            TestContext.Current.CancellationToken));

        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Execute_DependencyKeepsFailing_OpensTheCircuitAndFailsFast()
    {
        ResiliencePipeline pipeline = Build(new() { ["MaxRetryAttempts"] = "0", ["CircuitBreakerMinimumThroughput"] = "3" });
        int attempts = 0;
        for (int call = 0; call < 3; call++)
        {
            await Assert.ThrowsAsync<TimeoutException>(async () => await pipeline.ExecuteAsync(
                _ =>
                {
                    attempts++;
                    throw new TimeoutException();
                },
                TestContext.Current.CancellationToken));
        }

        BrokenCircuitException broken = await Assert.ThrowsAsync<BrokenCircuitException>(
            async () => await pipeline.ExecuteAsync(_ => ValueTask.CompletedTask, TestContext.Current.CancellationToken));

        Assert.Equal(3, attempts);
        Assert.NotNull(broken.RetryAfter);
    }

    [Fact]
    public void AddDependencyResiliencePipeline_ResolvedTwiceByName_ReturnsTheSameKeyedInstance()
    {
        using ServiceProvider services = Services();

        Assert.Same(
            services.GetRequiredKeyedService<ResiliencePipeline>(Name),
            services.GetRequiredKeyedService<ResiliencePipeline>(Name));
    }

    public static TheoryData<Exception, bool> Failures => new()
    {
        { new SocketException((int)SocketError.ConnectionReset), true },
        { new TimeoutException(), true },
        { new TimeoutRejectedException(), true },
        { new IOException("Connection reset.", new SocketException((int)SocketError.ConnectionReset)), true },
        { new HttpRequestException("Connection refused.", new SocketException((int)SocketError.ConnectionRefused)), true },
        { new HttpRequestException(null, null, HttpStatusCode.ServiceUnavailable), true },
        { new HttpRequestException(null, null, HttpStatusCode.TooManyRequests), true },
        { new HttpRequestException(null, null, HttpStatusCode.BadRequest), false },
        { new InvalidOperationException("Wrapper.", new TimeoutException()), true },
        { new TestDbException(isTransient: true), true },
        { new TestDbException(isTransient: false), false },
        { new IOException("Disk full."), false },
        { new OperationCanceledException(), false },
        { new TaskCanceledException("Canceled by the caller.", new IOException("Read aborted.", new SocketException((int)SocketError.OperationAborted))), false },
        { new TaskCanceledException("HttpClient.Timeout elapsed.", new TimeoutException()), true },
        { new ArgumentException("Bad input."), false },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void IsNetworkFailure_EachKindOfFailure_ReturnsWhetherItIsTransient(Exception exception, bool expected) =>
        Assert.Equal(expected, TransientFailures.IsNetworkFailure(exception));

    private static ResiliencePipeline Build(Dictionary<string, string?>? settings = null) =>
        Services(settings).GetRequiredKeyedService<ResiliencePipeline>(Name);

    private static ServiceProvider Services(Dictionary<string, string?>? settings = null)
    {
        Dictionary<string, string?> values = new()
        {
            ["AttemptTimeout"] = "00:00:01",
            ["TotalTimeout"] = "00:00:05",
            ["RetryBaseDelay"] = "00:00:00.010",
            ["RetryMaxDelay"] = "00:00:00.050",
        };
        foreach ((string key, string? value) in settings ?? [])
        {
            values[key] = value;
        }

        ServiceCollection services = new();
        services.AddLogging();
        services.AddDependencyResiliencePipeline(
            Name,
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(),
            TransientFailures.IsNetworkFailure);
        return services.BuildServiceProvider();
    }

    private sealed class TestDbException(bool isTransient) : DbException("Simulated provider error.")
    {
        public override bool IsTransient => isTransient;
    }
}
