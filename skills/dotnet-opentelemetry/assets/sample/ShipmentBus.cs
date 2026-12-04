using System.Diagnostics;
using System.Threading.Channels;
using MyApp.Observability.Messaging;

namespace Sample.Orders;

/// <summary>
/// A shipment request queued for background processing, with the trace context of the request that produced it.
/// </summary>
/// <param name="OrderId">The order identifier.</param>
/// <param name="TraceContext">The W3C trace context fields (<c>traceparent</c>, <c>tracestate</c>).</param>
public sealed record ShipmentRequested(Guid OrderId, IReadOnlyDictionary<string, string> TraceContext);

/// <summary>
/// An in-process queue standing in for a broker or a Valkey stream: the trace context travels in the message the same way.
/// </summary>
public sealed class ShipmentBus
{
    private readonly Channel<ShipmentRequested> _channel = Channel.CreateBounded<ShipmentRequested>(new BoundedChannelOptions(1000)
    {
        SingleReader = true,
    });

    /// <summary>
    /// Gets the reader used by the consumer.
    /// </summary>
    public ChannelReader<ShipmentRequested> Reader => _channel.Reader;

    /// <summary>
    /// Queues a shipment with the current trace context.
    /// </summary>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="cancellationToken">Cancels the wait when the queue is full.</param>
    /// <returns>A task that completes when the message is queued.</returns>
    public ValueTask EnqueueAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        Dictionary<string, string> traceContext = [];
        MessageTraceContext.Inject(traceContext, Activity.Current);
        return _channel.Writer.WriteAsync(new ShipmentRequested(orderId, traceContext), cancellationToken);
    }
}

/// <summary>
/// Processes queued shipments, each in a consumer span that continues the trace of the request.
/// </summary>
/// <param name="bus">The bus.</param>
/// <param name="logger">The logger.</param>
public sealed class ShipmentConsumer(ShipmentBus bus, ILogger<ShipmentConsumer> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (ShipmentRequested message in bus.Reader.ReadAllAsync(stoppingToken))
        {
            // The logs written inside the span carry the request's trace identifier.
            using Activity? activity = MessageTraceContext.StartConsumerActivity(OrderTelemetry.Source, "process shipment", message.TraceContext);
            activity?.SetTag("order.id", message.OrderId);
            OrderTelemetry.ShipmentProcessed(logger, message.OrderId);
        }
    }
}
