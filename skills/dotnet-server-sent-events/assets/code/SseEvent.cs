using System.Net.ServerSentEvents;

namespace MyApp.ServerSentEvents;

/// <summary>
/// An event published to server-sent event subscribers, with its data serialized once and shared by every subscriber.
/// </summary>
/// <param name="Id">The event identifier the client sends back in <c>Last-Event-ID</c>; no line breaks.</param>
/// <param name="Type">The event type (the <c>event:</c> field); no line breaks.</param>
/// <param name="Data">The serialized payload, usually JSON.</param>
/// <param name="Audience">
/// The key of the subscribers that may receive the event (a user, tenant or group identifier), or <see langword="null"/>
/// for every subscriber of the stream.
/// </param>
public sealed record SseEvent(string Id, string Type, string Data, string? Audience = null)
{
    /// <summary>
    /// Converts the event to the item that <c>TypedResults.ServerSentEvents</c> writes.
    /// </summary>
    /// <returns>The item with the data, type and identifier of the event.</returns>
    public SseItem<string> ToSseItem() => new(Data, Type) { EventId = Id };
}
