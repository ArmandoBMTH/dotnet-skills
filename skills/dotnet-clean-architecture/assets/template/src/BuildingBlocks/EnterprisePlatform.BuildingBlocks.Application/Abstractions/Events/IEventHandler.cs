namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

/// <summary>
/// Handles an integration event of another module (or of its own). Registered with
/// <c>AddInboxHandlers</c>, which puts it behind the consuming module's inbox so it runs once per event.
/// </summary>
/// <typeparam name="TEvent">The integration event.</typeparam>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "A handler of integration events in the vocabulary of the architecture, not a .NET event delegate.")]
public interface IEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    /// <summary>
    /// Handles the event. Change state through the module's unit of work; the inbox record is saved with it.
    /// </summary>
    /// <param name="integrationEvent">The event.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the event was handled.</returns>
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken = default);
}
