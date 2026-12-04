using System.Text.Json;
using MyApp.ServerSentEvents;

namespace Sample.Orders;

/// <summary>
/// Publishes order status changes to the order stream. Call it after the change is committed to the database, so clients
/// never see a change that was rolled back.
/// </summary>
/// <param name="hub">The order stream hub.</param>
public sealed class OrderStatusNotifier([FromKeyedServices(OrderEndpoints.StreamName)] SseEventHub hub)
{
    /// <summary>
    /// The event type of an order status change.
    /// </summary>
    public const string StatusChangedEventType = "order-status-changed";

    /// <summary>
    /// The event type of an announcement for every user.
    /// </summary>
    public const string AnnouncementEventType = "announcement";

    /// <summary>
    /// Publishes a status change to the owner of the order.
    /// </summary>
    /// <param name="ownerId">The user who owns the order.</param>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="status">The new status.</param>
    /// <returns>The identifier of the published event.</returns>
    public string StatusChanged(string ownerId, Guid orderId, string status)
    {
        // Serialized once here; every subscriber shares the same string.
        string data = JsonSerializer.Serialize(new OrderStatusChanged(orderId, status), OrderJsonContext.Default.OrderStatusChanged);
        return hub.Publish(StatusChangedEventType, data, audience: ownerId).Id;
    }

    /// <summary>
    /// Publishes an announcement to every connected user.
    /// </summary>
    /// <param name="message">The announcement text.</param>
    /// <returns>The identifier of the published event.</returns>
    public string Announce(string message)
    {
        string data = JsonSerializer.Serialize(new Announcement(message), OrderJsonContext.Default.Announcement);
        return hub.Publish(AnnouncementEventType, data).Id;
    }
}
