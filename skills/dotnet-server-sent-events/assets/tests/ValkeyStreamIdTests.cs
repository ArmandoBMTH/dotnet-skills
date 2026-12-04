using MyApp.ServerSentEvents.Valkey;

namespace MyApp.ServerSentEvents.Tests;

public sealed class ValkeyStreamIdTests
{
    [Theory]
    [InlineData("1767225600001-0", "1767225600000-9", true)]
    [InlineData("1767225600000-10", "1767225600000-9", true)]
    [InlineData("1767225600000-9", "1767225600000-9", false)]
    [InlineData("1767225600000-8", "1767225600000-9", false)]
    [InlineData("3f9a1c2e-42", "1767225600000-9", false)]
    [InlineData("1767225600000-9", "not-an-id", false)]
    public void IsAfter_TwoStreamIds_ComparesTimeThenSequence(string first, string second, bool expected)
    {
        Assert.Equal(expected, ValkeyStreamId.IsAfter(first, second));
    }
}
