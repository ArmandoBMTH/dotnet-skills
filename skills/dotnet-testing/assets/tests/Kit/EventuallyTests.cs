namespace MyApp.Testing.Tests;

public sealed class EventuallyTests
{
    [Fact]
    public async Task AssertAsync_ConditionBecomesTrue_ReturnsWithoutWaitingForTheTimeout()
    {
        int attempts = 0;

        await Eventually.AssertAsync(() => Assert.True(++attempts >= 3), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task AssertAsync_ConditionNeverTrue_RethrowsTheLastAssertionFailure()
    {
        int attempts = 0;

        Xunit.Sdk.EqualException failure = await Assert.ThrowsAsync<Xunit.Sdk.EqualException>(
            () => Eventually.AssertAsync(() => Assert.Equal(-1, ++attempts), TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));

        Assert.Contains(attempts.ToString(System.Globalization.CultureInfo.InvariantCulture), failure.Message, StringComparison.Ordinal);
    }
}
