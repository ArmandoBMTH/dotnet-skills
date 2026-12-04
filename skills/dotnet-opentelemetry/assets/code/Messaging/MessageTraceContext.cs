using System.Diagnostics;

namespace MyApp.Observability.Messaging;

/// <summary>
/// Carries the W3C trace context (<c>traceparent</c>, <c>tracestate</c>) inside messages, queue entries and records
/// (Valkey streams, broker headers, outbox rows), so the work done by a consumer joins the trace of the request that
/// produced it.
/// </summary>
/// <remarks>
/// Only the trace context travels, never baggage: messages are stored and may be read by other systems. The values use
/// the W3C formats, the same ones HTTP uses, so any OpenTelemetry-aware consumer understands them.
/// </remarks>
public static class MessageTraceContext
{
    /// <summary>
    /// The field name of the W3C <c>traceparent</c> value.
    /// </summary>
    public const string TraceParentKey = "traceparent";

    /// <summary>
    /// The field name of the W3C <c>tracestate</c> value.
    /// </summary>
    public const string TraceStateKey = "tracestate";

    /// <summary>
    /// Writes the context of an activity (by default the current one) into a message's fields.
    /// </summary>
    /// <param name="carrier">The fields or headers of the message.</param>
    /// <param name="activity">The activity whose context travels; <see cref="Activity.Current"/> when omitted.</param>
    /// <returns><see langword="true"/> when a context was written.</returns>
    public static bool Inject(IDictionary<string, string> carrier, Activity? activity = null)
    {
        ArgumentNullException.ThrowIfNull(carrier);
        activity ??= Activity.Current;
        if (activity is null || activity.IdFormat != ActivityIdFormat.W3C)
        {
            return false;
        }

        // Activity.Id of a W3C activity is the traceparent: 00-<trace-id>-<span-id>-<flags>.
        carrier[TraceParentKey] = activity.Id!;
        if (!string.IsNullOrEmpty(activity.TraceStateString))
        {
            carrier[TraceStateKey] = activity.TraceStateString;
        }

        return true;
    }

    /// <summary>
    /// Reads a context from a message's fields. Values that are missing or malformed yield no context.
    /// </summary>
    /// <param name="carrier">The fields or headers of the message.</param>
    /// <param name="context">The remote context.</param>
    /// <returns><see langword="true"/> when a valid context was found.</returns>
    public static bool TryExtract(IReadOnlyDictionary<string, string> carrier, out ActivityContext context)
    {
        ArgumentNullException.ThrowIfNull(carrier);
        context = default;
        return carrier.TryGetValue(TraceParentKey, out string? traceParent)
            && ActivityContext.TryParse(traceParent, carrier.GetValueOrDefault(TraceStateKey), isRemote: true, out context);
    }

    /// <summary>
    /// Starts the consumer activity of one message. With <paramref name="continueTrace"/> the activity is a child of the
    /// producer's span (one trace from the request to the consumer); otherwise it is linked to the producer, which is the
    /// convention for batches, retries and messages processed much later.
    /// </summary>
    /// <remarks>
    /// When linked, the activity starts a new trace if no activity is current, and becomes a child of the current one (for
    /// example a span that processes a batch) otherwise, still linked to the producer.
    /// </remarks>
    /// <param name="source">The consumer's activity source.</param>
    /// <param name="name">The span name, for example <c>process order-shipped</c>.</param>
    /// <param name="carrier">The fields or headers of the message.</param>
    /// <param name="continueTrace">Whether the consumer span continues the producer's trace.</param>
    /// <returns>
    /// The activity, or <see langword="null"/> when nobody listens to the source; dispose it. A dropped span is returned
    /// unrecorded: check <see cref="Activity.IsAllDataRequested"/> before computing expensive tags.
    /// </returns>
    public static Activity? StartConsumerActivity(ActivitySource source, string name, IReadOnlyDictionary<string, string> carrier, bool continueTrace = true)
    {
        ArgumentNullException.ThrowIfNull(carrier);
        return StartConsumerActivity(source, name, carrier.GetValueOrDefault(TraceParentKey), carrier.GetValueOrDefault(TraceStateKey), continueTrace);
    }

    /// <summary>
    /// Starts the consumer activity of a record that stores the trace context in its own columns, such as an outbox row.
    /// </summary>
    /// <param name="source">The consumer's activity source.</param>
    /// <param name="name">The span name, for example <c>dispatch order-placed</c>.</param>
    /// <param name="traceParent">The stored <c>traceparent</c>, or <see langword="null"/>.</param>
    /// <param name="traceState">The stored <c>tracestate</c>, or <see langword="null"/>.</param>
    /// <param name="continueTrace">Whether the consumer span continues the producer's trace or links to it.</param>
    /// <returns>
    /// The activity, or <see langword="null"/> when nobody listens to the source; dispose it. A dropped span is returned
    /// unrecorded: check <see cref="Activity.IsAllDataRequested"/> before computing expensive tags.
    /// </returns>
    public static Activity? StartConsumerActivity(ActivitySource source, string name, string? traceParent, string? traceState = null, bool continueTrace = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!ActivityContext.TryParse(traceParent, traceState, isRemote: true, out ActivityContext producer))
        {
            return source.StartActivity(name, ActivityKind.Consumer);
        }

        return continueTrace
            ? source.StartActivity(name, ActivityKind.Consumer, producer)
            : source.StartActivity(name, ActivityKind.Consumer, parentContext: default, links: [new ActivityLink(producer)]);
    }
}
