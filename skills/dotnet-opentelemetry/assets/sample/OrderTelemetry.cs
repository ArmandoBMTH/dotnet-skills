using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Sample.Orders;

/// <summary>
/// The activity source, meter and log messages of the order service: one static instance of each per component.
/// </summary>
public static partial class OrderTelemetry
{
    /// <summary>
    /// The name of the activity source and meter, registered with <c>AddObservability</c>.
    /// </summary>
    public const string Name = "Sample.Orders";

    /// <summary>
    /// The activity source of the order service.
    /// </summary>
    public static readonly ActivitySource Source = new(Name);

    private static readonly Meter s_meter = new(Name);

    /// <summary>
    /// Counts shipments requested, tagged with the outcome (low cardinality: never an order or user identifier).
    /// </summary>
    public static readonly Counter<long> ShipmentsRequested = s_meter.CreateCounter<long>(
        "orders.shipments.requested", unit: "{shipment}", description: "Shipments requested.");

    [LoggerMessage(Level = LogLevel.Information, Message = "Shipment of order {OrderId} requested; {Reserved} items reserved")]
    internal static partial void ShipmentRequested(ILogger logger, Guid orderId, int reserved);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Inventory could not reserve order {OrderId}: status {StatusCode}")]
    internal static partial void ReservationFailed(ILogger logger, Guid orderId, int statusCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Shipment of order {OrderId} processed")]
    internal static partial void ShipmentProcessed(ILogger logger, Guid orderId);
}
