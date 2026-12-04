using Microsoft.AspNetCore.Http;

namespace MyApp.ServerSentEvents.Tests;

public sealed class LastEventIdTests
{
    [Theory]
    [InlineData("1a2b3c4d-42")]
    [InlineData("1767225600000-0")]
    public void TryRead_ValidHeader_ReturnsTheIdentifier(string value)
    {
        DefaultHttpContext context = new();
        context.Request.Headers[LastEventId.HeaderName] = value;

        Assert.True(LastEventId.TryRead(context.Request, out string? lastEventId));
        Assert.Equal(value, lastEventId);
    }

    [Fact]
    public void TryRead_HeaderAndQuery_PrefersTheHeader()
    {
        DefaultHttpContext context = new();
        context.Request.QueryString = new QueryString("?lastEventId=old-1");
        context.Request.Headers[LastEventId.HeaderName] = "new-2";

        Assert.True(LastEventId.TryRead(context.Request, out string? lastEventId));
        Assert.Equal("new-2", lastEventId);
    }

    [Fact]
    public void TryRead_OnlyQuery_ReturnsTheQueryValue()
    {
        DefaultHttpContext context = new();
        context.Request.QueryString = new QueryString("?lastEventId=abc-7");

        Assert.True(LastEventId.TryRead(context.Request, out string? lastEventId));
        Assert.Equal("abc-7", lastEventId);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void TryRead_MissingOrEmpty_ReturnsNoPosition(string? value)
    {
        DefaultHttpContext context = new();
        if (value is not null)
        {
            context.Request.Headers[LastEventId.HeaderName] = value;
        }

        Assert.True(LastEventId.TryRead(context.Request, out string? lastEventId));
        Assert.Null(lastEventId);
    }

    [Theory]
    [InlineData("<script>")]
    [InlineData("id with spaces")]
    [InlineData("caf\u00e9-1")]
    public void TryRead_UnexpectedCharacters_IsRejected(string value)
    {
        DefaultHttpContext context = new();
        context.Request.Headers[LastEventId.HeaderName] = value;

        Assert.False(LastEventId.TryRead(context.Request, out _));
    }

    [Fact]
    public void TryRead_TooLong_IsRejected()
    {
        DefaultHttpContext context = new();
        context.Request.Headers[LastEventId.HeaderName] = new string('a', LastEventId.MaxLength + 1);

        Assert.False(LastEventId.TryRead(context.Request, out _));
    }

    [Fact]
    public void TryRead_RepeatedHeader_IsRejected()
    {
        DefaultHttpContext context = new();
        context.Request.Headers[LastEventId.HeaderName] = new(["a-1", "b-2"]);

        Assert.False(LastEventId.TryRead(context.Request, out _));
    }
}
