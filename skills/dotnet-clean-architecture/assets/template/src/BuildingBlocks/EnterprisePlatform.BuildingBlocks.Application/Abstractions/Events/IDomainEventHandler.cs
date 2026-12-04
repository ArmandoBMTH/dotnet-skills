namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

/// <summary>
/// Handles a domain event of the same module, inside the transaction that raised it: before the changes are saved, so
/// its own changes (another aggregate, an integration event in the outbox) commit together or not at all.
/// </summary>
/// <typeparam name="TEvent">The domain event.</typeparam>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "A handler of domain events in the vocabulary of the architecture, not a .NET event delegate.")]
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    /// <summary>
    /// Handles the event.
    /// </summary>
    /// <param name="domainEvent">The event.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the event was handled.</returns>
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken = default);
}
