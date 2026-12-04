using System.Text;
using MyApp.Redis.Idempotency;

namespace MyApp.Redis.Tests;

public sealed class RedisIdempotencyStoreTests(ValkeyContainerFixture valkey) : IClassFixture<ValkeyContainerFixture>
{
    private static readonly TimeSpan s_processing = TimeSpan.FromSeconds(30);

    private readonly RedisIdempotencyStore _store = new(valkey.Connection, new RedisKeyspace("tests"));
    private readonly string _fingerprint = RedisIdempotencyStore.Fingerprint(Encoding.UTF8.GetBytes("""{"amount":10}"""));

    [Fact]
    public async Task BeginAsync_NewKey_ReturnsStartedThenInProgress()
    {
        string key = NewKey();

        IdempotencyCheck first = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);
        IdempotencyCheck duplicate = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        Assert.Equal(IdempotencyStatus.Started, first.Status);
        Assert.Equal(IdempotencyStatus.InProgress, duplicate.Status);
    }

    [Fact]
    public async Task BeginAsync_AfterCompletion_ReturnsTheStoredResponse()
    {
        string key = NewKey();
        IdempotencyCheck started = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);
        bool completed = await _store.CompleteAsync("payment", key, _fingerprint, started.AttemptToken!, """{"status":201,"body":{"paymentId":"p-1|a"}}""", TimeSpan.FromHours(24));

        IdempotencyCheck duplicate = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        Assert.True(completed);
        Assert.Equal(IdempotencyStatus.Completed, duplicate.Status);
        Assert.Equal("""{"status":201,"body":{"paymentId":"p-1|a"}}""", duplicate.StoredResponse);
    }

    [Fact]
    public async Task BeginAsync_SameKeyDifferentRequest_ReturnsKeyReused()
    {
        string key = NewKey();
        Assert.Equal(IdempotencyStatus.Started, (await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken)).Status);
        string other = RedisIdempotencyStore.Fingerprint(Encoding.UTF8.GetBytes("""{"amount":99}"""));

        IdempotencyCheck reused = await _store.BeginAsync("payment", key, other, s_processing, TestContext.Current.CancellationToken);

        Assert.Equal(IdempotencyStatus.KeyReused, reused.Status);
    }

    [Fact]
    public async Task AbandonAsync_AfterFailure_LetsTheRetryStart()
    {
        string key = NewKey();
        IdempotencyCheck started = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        bool abandoned = await _store.AbandonAsync("payment", key, _fingerprint, started.AttemptToken!);
        IdempotencyCheck retry = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        Assert.True(abandoned);
        Assert.Equal(IdempotencyStatus.Started, retry.Status);
    }

    [Fact]
    public async Task BeginAsync_ProcessingTimeoutElapsed_LetsAnotherInstanceStart()
    {
        string key = NewKey();
        Assert.Equal(IdempotencyStatus.Started, (await _store.BeginAsync("payment", key, _fingerprint, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)).Status);
        // audit-tests: ignore TS004 (expiry runs on the server clock).
        await Task.Delay(TimeSpan.FromSeconds(1.3), TestContext.Current.CancellationToken);

        IdempotencyCheck retry = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        Assert.Equal(IdempotencyStatus.Started, retry.Status);
    }

    [Fact]
    public async Task AbandonAndCompleteAsync_StaleAttempt_DoNotTouchTheNewerAttempt()
    {
        string key = NewKey();
        IdempotencyCheck stale = await _store.BeginAsync("payment", key, _fingerprint, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        // audit-tests: ignore TS004 (expiry runs on the server clock).
        await Task.Delay(TimeSpan.FromSeconds(1.3), TestContext.Current.CancellationToken);
        IdempotencyCheck current = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        bool abandoned = await _store.AbandonAsync("payment", key, _fingerprint, stale.AttemptToken!);
        bool completed = await _store.CompleteAsync("payment", key, _fingerprint, stale.AttemptToken!, "{}", TimeSpan.FromHours(1));
        IdempotencyCheck duplicate = await _store.BeginAsync("payment", key, _fingerprint, s_processing, TestContext.Current.CancellationToken);

        Assert.Equal(IdempotencyStatus.Started, current.Status);
        Assert.False(abandoned);
        Assert.False(completed);
        Assert.Equal(IdempotencyStatus.InProgress, duplicate.Status);
    }

    [Fact]
    public async Task CompleteAsync_ZeroRetention_Throws()
    {
        IdempotencyCheck started = await _store.BeginAsync("payment", NewKey(), _fingerprint, s_processing, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _store.CompleteAsync("payment", NewKey(), _fingerprint, started.AttemptToken!, "{}", TimeSpan.Zero));
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");
}
