using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sample.Orders;

/// <summary>
/// The payload of an order status change event.
/// </summary>
/// <param name="OrderId">The order identifier.</param>
/// <param name="Status">The new status.</param>
public sealed record OrderStatusChanged(Guid OrderId, string Status);

/// <summary>
/// The payload of an announcement for every user.
/// </summary>
/// <param name="Message">The announcement text.</param>
public sealed record Announcement(string Message);

/// <summary>
/// A position in the order stream, to open the stream from it without a gap.
/// </summary>
/// <param name="LastEventId">The identifier of the last published event.</param>
public sealed record StreamPosition(string LastEventId);

/// <summary>
/// Source-generated JSON metadata for the event payloads, with web defaults (camelCase).
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(OrderStatusChanged))]
[JsonSerializable(typeof(Announcement))]
public sealed partial class OrderJsonContext : JsonSerializerContext;
