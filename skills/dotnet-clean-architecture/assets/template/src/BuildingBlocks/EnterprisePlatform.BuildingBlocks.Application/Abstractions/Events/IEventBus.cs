namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

/// <summary>
/// The transport that delivers integration events to their handlers: in process inside the monolith, or a broker such as
/// RabbitMQ. Only the outbox processors call it, after the publishing transaction committed; handlers publish through
/// <see cref="Persistence.IUnitOfWork.AddIntegrationEvent"/> instead.
/// </summary>
public interface IEventBus
{
    /// <summary>
    /// Delivers an event. Delivery is at least once: handlers must be idempotent.
    /// </summary>
    /// <param name="integrationEvent">The event.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when every handler processed it (in process) or the broker accepted it.</returns>
    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default);
}
