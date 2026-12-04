using System.Diagnostics;
using MyApp.Observability.Messaging;

namespace MyApp.Observability.Tests;

public sealed class MessageTraceContextTests : IDisposable
{
    private readonly ActivitySource _source = new($"tests-{Guid.NewGuid():N}");
    private readonly ActivityListener _listener;

    public MessageTraceContextTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source == _source,
            Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    [Fact]
    public void StartConsumerActivity_AfterInject_ContinuesTheProducerTrace()
    {
        Dictionary<string, string> fields = [];
        // audit-observability: ignore OBS011 (disposed explicitly below, before the consumer starts).
        Activity producer = _source.StartActivity("publish", ActivityKind.Producer)!;
        producer.TraceStateString = "vendor=value";
        Assert.True(MessageTraceContext.Inject(fields, producer));

        // The producer ends first, so only the message fields can connect the consumer to it.
        producer.Dispose();
        Assert.Null(Activity.Current);
        using Activity consumer = MessageTraceContext.StartConsumerActivity(_source, "process", fields)!;

        Assert.Equal(producer.TraceId, consumer.TraceId);
        Assert.Equal(producer.SpanId, consumer.ParentSpanId);
        Assert.Equal("vendor=value", consumer.TraceStateString);
    }

    [Fact]
    public void StartConsumerActivity_WithoutContinuingTheTrace_LinksToTheProducer()
    {
        Dictionary<string, string> fields = [];
        // audit-observability: ignore OBS011 (disposed explicitly below, before the consumer starts).
        Activity producer = _source.StartActivity("publish", ActivityKind.Producer)!;
        MessageTraceContext.Inject(fields, producer);
        producer.Dispose();

        using Activity consumer = MessageTraceContext.StartConsumerActivity(_source, "process", fields, continueTrace: false)!;

        Assert.NotEqual(producer.TraceId, consumer.TraceId);
        Assert.Equal(producer.TraceId, Assert.Single(consumer.Links).Context.TraceId);
    }

    [Theory]
    [InlineData("not-a-traceparent")]
    [InlineData("00-00000000000000000000000000000000-b7ad6b7169203331-01")]
    public void StartConsumerActivity_MalformedContext_StartsANewTrace(string traceparent)
    {
        Dictionary<string, string> fields = new() { [MessageTraceContext.TraceParentKey] = traceparent };

        using Activity consumer = MessageTraceContext.StartConsumerActivity(_source, "process", fields)!;

        Assert.Equal(default, consumer.ParentSpanId);
    }

    [Fact]
    public void StartConsumerActivity_FromAStoredTraceparent_LinksToTheProducer()
    {
        const string Stored = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        using Activity consumer = MessageTraceContext.StartConsumerActivity(_source, "dispatch", Stored, continueTrace: false)!;

        Assert.Equal("0af7651916cd43dd8448eb211c80319c", Assert.Single(consumer.Links).Context.TraceId.ToHexString());
    }

    [Fact]
    public void Inject_WithoutActivity_WritesNothing()
    {
        Dictionary<string, string> fields = [];

        Assert.False(MessageTraceContext.Inject(fields, activity: null));
        Assert.Empty(fields);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _source.Dispose();
    }
}
