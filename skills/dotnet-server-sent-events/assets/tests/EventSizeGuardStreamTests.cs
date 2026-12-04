using System.Net.ServerSentEvents;
using System.Text;
using MyApp.ServerSentEvents.Client;

namespace MyApp.ServerSentEvents.Tests;

public sealed class EventSizeGuardStreamTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public async Task Parse_EventsUnderTheLimit_AreReadWithAnyLineTerminator(string newLine)
    {
        // Each event is 15 bytes; together they exceed the 20-byte limit, which only applies per event.
        string body = string.Concat(Enumerable.Range(1, 5).Select(index => $"data: payload-{index}{newLine}{newLine}"));

        List<string> data = await ParseAsync(body, maxEventBytes: 20);

        Assert.Equal(5, data.Count);
    }

    [Fact]
    public async Task Parse_EventOverTheLimit_Throws()
    {
        string body = $"data: {new string('x', 100)}\n\n";

        await Assert.ThrowsAsync<InvalidDataException>(() => ParseAsync(body, maxEventBytes: 64));
    }

    [Fact]
    public async Task Parse_ManyLinesInOneEvent_CountsTheWholeEvent()
    {
        string body = string.Concat(Enumerable.Repeat("data: 0123456789\n", 10)) + "\n";

        await Assert.ThrowsAsync<InvalidDataException>(() => ParseAsync(body, maxEventBytes: 64));
    }

    private static async Task<List<string>> ParseAsync(string body, int maxEventBytes)
    {
        await using EventSizeGuardStream stream = new(new MemoryStream(Encoding.UTF8.GetBytes(body)), maxEventBytes);
        List<string> data = [];
        await foreach (SseItem<string> item in SseParser.Create(stream).EnumerateAsync(TestContext.Current.CancellationToken))
        {
            data.Add(item.Data);
        }

        return data;
    }
}
