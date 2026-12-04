using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MyApp.Resilience.Http;
using Polly.CircuitBreaker;
using Polly.RateLimiting;

namespace MyApp.Resilience.Tests;

/// <summary>
/// The standard pipeline as <c>AddResilientHttpClient</c> configures it, against a stub dependency: which requests are
/// retried, how timeouts, <c>Retry-After</c>, the circuit breaker and the concurrency limit behave.
/// </summary>
public sealed class ResilientHttpClientTests
{
    private const string OperationKey = "0b6c3f9e-5f1d-4f6a-9a0e-2c7d1e8b4a51";

    private static readonly Dictionary<string, string?> s_fastSettings = new()
    {
        ["BaseAddress"] = "http://dependency.test/",
        ["AttemptTimeout"] = "00:00:00.300",
        ["TotalTimeout"] = "00:00:03",
        ["MaxRetryAttempts"] = "2",
        ["RetryBaseDelay"] = "00:00:00.010",
        ["RetryMaxDelay"] = "00:00:01.500",
        ["ConnectTimeout"] = "00:00:00.100",
        ["CircuitBreakerMinimumThroughput"] = "4",
        ["CircuitBreakerSamplingDuration"] = "00:00:05",
        ["CircuitBreakerBreakDuration"] = "00:00:05",
    };

    [Fact]
    public async Task Get_TransientStatusThenSuccess_RetriesAndReturns200()
    {
        StubHttpHandler dependency = StubHttpHandler.Sequence(503, 503, 200);
        using ServiceProvider services = Build(dependency);

        using HttpResponseMessage response = await Client(services).GetAsync("items/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, dependency.Received.Count);
    }

    [Fact]
    public async Task Get_RetriesDisabled_SendsOneAttempt()
    {
        StubHttpHandler dependency = StubHttpHandler.Sequence(503, 200);
        using ServiceProvider services = Build(dependency, new() { ["MaxRetryAttempts"] = "0" });

        using HttpResponseMessage response = await Client(services).GetAsync("items/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Single(dependency.Received);
    }

    [Fact]
    public async Task Post_WithoutIdempotencyKey_IsNotRetried()
    {
        StubHttpHandler dependency = StubHttpHandler.Sequence(503, 201);
        using ServiceProvider services = Build(dependency);

        using HttpResponseMessage response = await Client(services).PostAsJsonAsync("items", new { Name = "a" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Single(dependency.Received);
    }

    [Fact]
    public async Task Post_WithIdempotencyKey_IsRetriedWithTheSameKeyAndBody()
    {
        StubHttpHandler dependency = StubHttpHandler.Sequence(503, 201);
        using ServiceProvider services = Build(dependency);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "items")
        {
            Content = JsonContent.Create(new { Name = "a" }),
        }.WithIdempotencyKey(OperationKey);

        using HttpResponseMessage response = await Client(services).SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Collection(
            dependency.Received,
            first => Assert.Equal((OperationKey, "{\"name\":\"a\"}"), (first.IdempotencyKey, first.Body)),
            second => Assert.Equal((OperationKey, "{\"name\":\"a\"}"), (second.IdempotencyKey, second.Body)));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(404)]
    [InlineData(409)]
    public async Task Get_ClientError_IsNotRetried(int status)
    {
        StubHttpHandler dependency = StubHttpHandler.Sequence(status, 200);
        using ServiceProvider services = Build(dependency);

        using HttpResponseMessage response = await Client(services).GetAsync("items/1", TestContext.Current.CancellationToken);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Single(dependency.Received);
    }

    [Fact]
    public async Task Get_RetryAfterLongerThanMaxDelay_ReturnsTheResponseWithoutWaiting()
    {
        StubHttpHandler dependency = new((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Headers = { RetryAfter = new(TimeSpan.FromSeconds(120)) },
        }));
        using ServiceProvider services = Build(dependency);

        using HttpResponseMessage response = await Client(services).GetAsync("items/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(120), response.Headers.RetryAfter?.Delta);
        Assert.Single(dependency.Received);
    }

    [Fact]
    public async Task Get_RetryAfterWithinMaxDelay_WaitsThatLongBeforeRetrying()
    {
        StubHttpHandler dependency = new((attempt, _, _) => Task.FromResult(attempt == 1
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(1)) } }
            : new HttpResponseMessage(HttpStatusCode.OK)));
        using ServiceProvider services = Build(dependency);

        using HttpResponseMessage response = await Client(services).GetAsync("items/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        TimeSpan waited = dependency.Received[1].ReceivedAt - dependency.Received[0].ReceivedAt;
        Assert.InRange(waited, TimeSpan.FromMilliseconds(950), TimeSpan.FromMilliseconds(2500));
    }

    [Fact]
    public async Task Get_SlowAttempt_IsCutByTheAttemptTimeoutAndRetried()
    {
        StubHttpHandler dependency = new(async (attempt, _, cancellationToken) =>
        {
            if (attempt == 1)
            {
                // audit-tests: ignore TS004 (a hung dependency that only the attempt timeout can stop).
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using ServiceProvider services = Build(dependency);

        using HttpResponseMessage response = await Client(services).GetAsync("items/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, dependency.Received.Count);
        Assert.InRange(dependency.Received[1].ReceivedAt - dependency.Received[0].ReceivedAt, TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Get_DependencyKeepsFailing_OpensTheCircuitAndFailsFastWithoutCallingIt()
    {
        StubHttpHandler dependency = StubHttpHandler.Sequence(500);
        using ServiceProvider services = Build(dependency);
        HttpClient client = Client(services);

        // Two calls of three attempts each reach the minimum throughput of 4 with every attempt failed.
        for (int call = 0; call < 2; call++)
        {
            try
            {
                using HttpResponseMessage failed = await client.GetAsync("items/1", TestContext.Current.CancellationToken);
            }
            catch (BrokenCircuitException)
            {
                // The circuit can open between the attempts of the second call.
            }
        }

        int attemptsBefore = dependency.Received.Count;
        await Assert.ThrowsAsync<BrokenCircuitException>(() => client.GetAsync("items/1", TestContext.Current.CancellationToken));
        Assert.Equal(attemptsBefore, dependency.Received.Count);
    }

    [Fact]
    public async Task Get_MoreConcurrentRequestsThanAllowed_RejectsTheExtraOneAtOnce()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        StubHttpHandler dependency = new(async (_, _, cancellationToken) =>
        {
            await release.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using ServiceProvider services = Build(dependency, new() { ["MaxConcurrentRequests"] = "1", ["AttemptTimeout"] = "00:00:02" });
        HttpClient client = Client(services);

        Task<HttpResponseMessage> first = client.GetAsync("items/1", TestContext.Current.CancellationToken);
        while (dependency.Received.Count == 0)
        {
            // audit-tests: ignore TS004 (polling interval until the first request is in flight).
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<RateLimiterRejectedException>(() => client.GetAsync("items/2", TestContext.Current.CancellationToken));
        release.SetResult();
        using HttpResponseMessage response = await first;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("AttemptTimeout", "00:00:05", "shorter than TotalTimeout")]
    [InlineData("CircuitBreakerSamplingDuration", "00:00:00.500", "at least twice AttemptTimeout")]
    [InlineData("ConnectTimeout", "00:00:01", "ConnectTimeout must be positive and not longer than AttemptTimeout")]
    [InlineData("BaseAddress", "dependency.test", "BaseAddress must be an absolute URI")]
    [InlineData("MaxRetryAttempts", "50", "between 0 and 10")]
    [InlineData("AttemptTimeout", "00:00:00.005", "at least 10 ms")]
    [InlineData("CircuitBreakerBreakDuration", "2.00:00:00", "between 500 milliseconds and 1 day")]
    public void Options_InvalidCombination_FailsValidation(string key, string value, string expected)
    {
        using ServiceProvider services = Build(StubHttpHandler.Sequence(200), new() { [key] = value });

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => services.GetRequiredService<IOptionsMonitor<ResilientHttpClientOptions>>().Get(nameof(ITestDependency)));

        Assert.Contains(exception.Failures, failure => failure.Contains(expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("order-42")]
    [InlineData("0b6c3f9e 5f1d 4f6a 9a0e 2c7d1e8b4a51")]
    [InlineData("0b6c3f9e-5f1d-4f6a-9a0e-2c7d1e8b4a51-0b6c3f9e-5f1d-4f6a-9a0e-2c7d1e8b4a51")]
    public void WithIdempotencyKey_KeyOutsideTheServersFormat_Throws(string key)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "items");

        Assert.Throws<ArgumentException>(() => request.WithIdempotencyKey(key));
    }

    private static ServiceProvider Build(StubHttpHandler dependency, Dictionary<string, string?>? overrides = null)
    {
        Dictionary<string, string?> settings = new(s_fastSettings);
        foreach ((string key, string? value) in overrides ?? [])
        {
            settings[key] = value;
        }

        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddResilientHttpClient<ITestDependency, TestDependency>(configuration)
            .ConfigurePrimaryHttpMessageHandler(() => dependency);
        return services.BuildServiceProvider();
    }

    private static HttpClient Client(IServiceProvider services) => services.GetRequiredService<ITestDependency>().Http;

    public interface ITestDependency
    {
        HttpClient Http { get; }
    }

    private sealed class TestDependency(HttpClient http) : ITestDependency
    {
        public HttpClient Http => http;
    }
}
