namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;

/// <summary>
/// One module's outbox, as a service: tests and operations tools publish pending messages on demand.
/// </summary>
public interface IOutboxProcessor
{
    /// <summary>
    /// Publishes one batch of pending messages.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the pass.</param>
    /// <returns>The number of messages published.</returns>
    Task<int> ProcessBatchAsync(CancellationToken cancellationToken);
}
