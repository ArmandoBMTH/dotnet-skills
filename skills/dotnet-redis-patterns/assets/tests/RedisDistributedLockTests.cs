using Microsoft.Extensions.Logging.Abstractions;
using MyApp.Redis.Locking;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace MyApp.Redis.Tests;

public sealed class RedisDistributedLockTests(ValkeyContainerFixture valkey) : IClassFixture<ValkeyContainerFixture>
{
    private readonly RedisDistributedLock _locks = new(valkey.Connection, new RedisKeyspace("tests"), TimeProvider.System, NullLogger<RedisDistributedLock>.Instance);

    [Fact]
    public async Task TryAcquireAsync_FreeResource_ReturnsHandleWithIncreasingFencingTokens()
    {
        string resourceId = NewId();

        long first;
        await using (DistributedLockHandle? handle = await AcquireAsync(resourceId))
        {
            first = Assert.IsType<DistributedLockHandle>(handle).FencingToken;
        }

        await using DistributedLockHandle? second = await AcquireAsync(resourceId);

        Assert.Equal(first + 1, Assert.IsType<DistributedLockHandle>(second).FencingToken);
    }

    [Fact]
    public async Task TryAcquireAsync_HeldByAnotherOwner_ReturnsNullAfterTheWait()
    {
        string resourceId = NewId();
        await using DistributedLockHandle? holder = await AcquireAsync(resourceId);

        DistributedLockHandle? contender = await _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);

        Assert.NotNull(holder);
        Assert.Null(contender);
    }

    [Fact]
    public async Task DisposeAsync_HeldLock_LetsTheNextOwnerAcquireIt()
    {
        string resourceId = NewId();
        DistributedLockHandle? holder = await AcquireAsync(resourceId);
        Task<DistributedLockHandle?> waiting = _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        await Assert.IsType<DistributedLockHandle>(holder).DisposeAsync();
        await using DistributedLockHandle? next = await waiting;

        Assert.NotNull(next);
    }

    [Fact]
    public async Task TryAcquireAsync_WorkLongerThanTheLease_RenewalKeepsTheLock()
    {
        string resourceId = NewId();
        await using DistributedLockHandle? holder = await _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(1), TimeSpan.Zero, TestContext.Current.CancellationToken);

        // The point is that time passes beyond the lease: the wait is the test (expiry uses the server clock).
        // audit-tests: ignore TS004 (the lease must expire).
        await Task.Delay(TimeSpan.FromSeconds(2.5), TestContext.Current.CancellationToken);
        DistributedLockHandle? contender = await _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(1), TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.Null(contender);
        Assert.False(Assert.IsType<DistributedLockHandle>(holder).LostToken.IsCancellationRequested);
    }

    [Fact]
    public async Task LostToken_KeyTakenByAnotherOwner_IsCanceledAndDisposeKeepsTheNewOwnersLock()
    {
        string resourceId = NewId();
        DistributedLockHandle handle = Assert.IsType<DistributedLockHandle>(
            await _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(1), TimeSpan.Zero, TestContext.Current.CancellationToken));

        // Simulates a lease lost during a pause: the key expires and another instance takes it.
        await valkey.Connection.GetDatabase().KeyDeleteAsync(handle.Key);
        await using DistributedLockHandle? newOwner = await AcquireAsync(resourceId);
        bool lost = await CanceledWithinAsync(TimeSpan.FromSeconds(1), handle.LostToken);
        await handle.DisposeAsync();

        Assert.True(lost);
        Assert.Equal(
            Assert.IsType<DistributedLockHandle>(newOwner).OwnerToken,
            (string?)await valkey.Connection.GetDatabase().StringGetAsync(handle.Key));
    }

    [Fact]
    public async Task TryAcquireAsync_UnlimitedWaitOnFreeResource_ReturnsHandle()
    {
        await using DistributedLockHandle? handle = await _locks.TryAcquireAsync("job", NewId(), TimeSpan.FromSeconds(5), TimeSpan.MaxValue, TestContext.Current.CancellationToken);

        Assert.NotNull(handle);
        Assert.EndsWith("}", handle.Key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryAcquireAsync_HeldDuringTheWholeWait_ReturnsNullWithoutOverrunningTheWait()
    {
        string resourceId = NewId();
        await using DistributedLockHandle? holder = await AcquireAsync(resourceId);
        long start = TimeProvider.System.GetTimestamp();

        DistributedLockHandle? contender = await _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1.2), TestContext.Current.CancellationToken);

        Assert.Null(contender);
        Assert.InRange(TimeProvider.System.GetElapsedTime(start), TimeSpan.FromSeconds(1.1), TimeSpan.FromSeconds(1.8));
    }

    [Fact]
    public async Task LostToken_ServerUnreachable_IsCanceledWithinTheLeaseAndDisposeDoesNotThrow()
    {
        RedisContainer server = await ValkeyContainerFixture.StartDisposableContainerAsync();
        await using ConnectionMultiplexer connection = await ConnectionMultiplexer.ConnectAsync(
            $"{server.GetConnectionString()},abortConnect=false,connectTimeout=500,asyncTimeout=500");
        RedisDistributedLock locks = new(connection, new RedisKeyspace("tests"), TimeProvider.System, NullLogger<RedisDistributedLock>.Instance);
        DistributedLockHandle handle = Assert.IsType<DistributedLockHandle>(
            await locks.TryAcquireAsync("job", NewId(), TimeSpan.FromSeconds(1), TimeSpan.Zero, TestContext.Current.CancellationToken));

        await server.StopAsync(TestContext.Current.CancellationToken);
        bool lost = await CanceledWithinAsync(TimeSpan.FromSeconds(1.5), handle.LostToken);
        Exception? disposeError = await Record.ExceptionAsync(() => handle.DisposeAsync().AsTask());
        await server.DisposeAsync();

        Assert.True(lost);
        Assert.Null(disposeError);
    }

    private Task<DistributedLockHandle?> AcquireAsync(string resourceId) =>
        _locks.TryAcquireAsync("job", resourceId, TimeSpan.FromSeconds(10), TimeSpan.Zero, TestContext.Current.CancellationToken);

    private static string NewId() => Guid.NewGuid().ToString("N");

    // Returns as soon as the token is canceled, or false when the limit passes first.
    private static async Task<bool> CanceledWithinAsync(TimeSpan limit, CancellationToken token)
    {
        TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration registration = token.Register(() => canceled.TrySetResult());
        // audit-tests: ignore TS004 (the upper bound of the wait for cancellation).
        Task finished = await Task.WhenAny(canceled.Task, Task.Delay(limit, TestContext.Current.CancellationToken));
        return finished == canceled.Task;
    }
}
