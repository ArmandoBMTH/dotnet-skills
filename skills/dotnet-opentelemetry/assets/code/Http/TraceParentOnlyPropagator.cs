using System.Diagnostics;

namespace MyApp.Observability.Http;

/// <summary>
/// Accepts only the <c>traceparent</c> of incoming requests: their <c>tracestate</c> and <c>baggage</c> are dropped, so
/// values chosen by an internet client never reach logs, decisions or downstream services. Outgoing propagation is
/// unchanged, including baggage the application adds itself.
/// </summary>
/// <param name="inner">The propagator that does the actual work, usually the default W3C propagator.</param>
public sealed class TraceParentOnlyPropagator(DistributedContextPropagator inner) : DistributedContextPropagator
{
    /// <inheritdoc />
    public override IReadOnlyCollection<string> Fields => inner.Fields;

    /// <inheritdoc />
    public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter) =>
        inner.Inject(activity, carrier, setter);

    /// <inheritdoc />
    public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter, out string? traceId, out string? traceState)
    {
        inner.ExtractTraceIdAndState(carrier, getter, out traceId, out _);
        traceState = null;
    }

    /// <inheritdoc />
    public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) => null;
}
