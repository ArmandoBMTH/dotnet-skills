namespace EnterprisePlatform.SharedKernel.Primitives;

/// <summary>
/// The non-generic view of an aggregate root, so infrastructure can collect domain events from any of them.
/// </summary>
public interface IAggregateRoot
{
    /// <summary>
    /// Gets the domain events raised since the last save.
    /// </summary>
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    /// <summary>
    /// Removes the raised domain events once they were dispatched.
    /// </summary>
    void ClearDomainEvents();
}
