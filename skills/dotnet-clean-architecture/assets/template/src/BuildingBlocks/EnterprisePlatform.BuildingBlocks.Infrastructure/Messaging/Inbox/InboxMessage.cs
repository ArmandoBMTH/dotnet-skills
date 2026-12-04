namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// Records that a handler of the consuming module processed an integration event, saved with the handler's changes. The
/// primary key (event, handler) rejects a second processing.
/// </summary>
/// <param name="EventId">The integration event identifier.</param>
/// <param name="Handler">The handler type's full name.</param>
/// <param name="ProcessedAt">When it was processed.</param>
public sealed record InboxMessage(Guid EventId, string Handler, DateTimeOffset ProcessedAt)
{
    /// <summary>
    /// The maximum length of <see cref="Handler"/>.
    /// </summary>
    public const int HandlerMaxLength = 300;
}
