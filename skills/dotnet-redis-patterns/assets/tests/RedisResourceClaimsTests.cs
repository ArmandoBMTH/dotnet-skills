using MyApp.Redis.Claims;
using MyApp.Results;

namespace MyApp.Redis.Tests;

public sealed class RedisResourceClaimsTests(ValkeyContainerFixture valkey) : IClassFixture<ValkeyContainerFixture>
{
    private static readonly TimeSpan s_duration = TimeSpan.FromMinutes(2);

    private readonly RedisResourceClaims _claims = new(valkey.Connection, new RedisKeyspace("tests"), TimeProvider.System);

    [Fact]
    public async Task ClaimAsync_FreeResource_ReturnsTheClaim()
    {
        Result<ResourceClaim> claim = await _claims.ClaimAsync("order", NewId(), "user-a", s_duration, TestContext.Current.CancellationToken);

        Assert.True(claim.IsSuccess);
        Assert.Equal("user-a", claim.Value.OwnerId);
    }

    [Fact]
    public async Task ClaimAsync_HeldByAnotherUser_ReturnsConflictWithHolderAndExpiry()
    {
        string orderId = NewId();
        Assert.True((await _claims.ClaimAsync("order", orderId, "user-a", s_duration, TestContext.Current.CancellationToken)).IsSuccess);

        Result<ResourceClaim> second = await _claims.ClaimAsync("order", orderId, "user-b", s_duration, TestContext.Current.CancellationToken);

        Error error = Assert.Single(second.Errors);
        Assert.Equal("Claim.HeldByAnother", error.Code);
        Assert.Equal(ErrorType.Conflict, error.Type);
        Assert.Equal("user-a", error.Metadata[ClaimErrors.HolderKey]);
        Assert.IsType<DateTimeOffset>(error.Metadata[ClaimErrors.ExpiresAtKey]);
    }

    [Fact]
    public async Task ClaimAsync_SameOwnerAgain_RenewsTheClaim()
    {
        string orderId = NewId();
        Assert.True((await _claims.ClaimAsync("order", orderId, "user-a", TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).IsSuccess);

        Result<ResourceClaim> again = await _claims.ClaimAsync("order", orderId, "user-a", s_duration, TestContext.Current.CancellationToken);

        Assert.True(again.IsSuccess);
        Assert.True(again.Value.ExpiresAt > TimeProvider.System.GetUtcNow().AddMinutes(1));
    }

    [Fact]
    public async Task ReleaseAsync_ByAnotherUser_ReturnsNotHeldAndKeepsTheClaim()
    {
        string orderId = NewId();
        Assert.True((await _claims.ClaimAsync("order", orderId, "user-a", s_duration, TestContext.Current.CancellationToken)).IsSuccess);

        Result released = await _claims.ReleaseAsync("order", orderId, "user-b");
        ResourceClaim? current = await _claims.GetAsync("order", orderId, TestContext.Current.CancellationToken);

        Assert.Equal(ClaimErrors.NotHeld, released.Error);
        Assert.Equal("user-a", current?.OwnerId);
    }

    [Fact]
    public async Task ReleaseAsync_ByOwner_LetsAnotherUserClaim()
    {
        string orderId = NewId();
        Assert.True((await _claims.ClaimAsync("order", orderId, "user-a", s_duration, TestContext.Current.CancellationToken)).IsSuccess);

        Result released = await _claims.ReleaseAsync("order", orderId, "user-a");
        Result<ResourceClaim> next = await _claims.ClaimAsync("order", orderId, "user-b", s_duration, TestContext.Current.CancellationToken);

        Assert.True(released.IsSuccess);
        Assert.True(next.IsSuccess);
    }

    [Fact]
    public async Task ClaimAsync_AfterTheClaimExpired_Succeeds()
    {
        string orderId = NewId();
        Assert.True((await _claims.ClaimAsync("order", orderId, "user-a", TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)).IsSuccess);
        // audit-tests: ignore TS004 (expiry runs on the server clock).
        await Task.Delay(TimeSpan.FromSeconds(1.3), TestContext.Current.CancellationToken);

        Result<ResourceClaim> next = await _claims.ClaimAsync("order", orderId, "user-b", s_duration, TestContext.Current.CancellationToken);
        Result<ResourceClaim> renewByFormerOwner = await _claims.RenewAsync("order", orderId, "user-a", s_duration, TestContext.Current.CancellationToken);

        Assert.True(next.IsSuccess);
        Assert.Equal(ClaimErrors.NotHeld, renewByFormerOwner.Error);
    }

    [Fact]
    public async Task ClaimAndGet_KeyWithoutExpiry_AgreeThatItIsHeldIndefinitely()
    {
        string orderId = NewId();
        await valkey.Connection.GetDatabase().StringSetAsync(new RedisKeyspace("tests").Claim("order", orderId), "user-x");

        ResourceClaim? current = await _claims.GetAsync("order", orderId, TestContext.Current.CancellationToken);
        Result<ResourceClaim> attempt = await _claims.ClaimAsync("order", orderId, "user-b", s_duration, TestContext.Current.CancellationToken);

        Assert.Equal(DateTimeOffset.MaxValue, current?.ExpiresAt);
        Assert.Equal(DateTimeOffset.MaxValue, attempt.Error.Metadata[ClaimErrors.ExpiresAtKey]);
    }

    private static string NewId() => Guid.NewGuid().ToString("N");
}
