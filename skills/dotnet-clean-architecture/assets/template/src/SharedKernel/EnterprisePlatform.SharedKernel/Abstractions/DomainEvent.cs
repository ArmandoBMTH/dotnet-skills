namespace EnterprisePlatform.SharedKernel.Abstractions;

/// <summary>
/// Base record of domain events: a new identifier per occurrence and the time the aggregate was given.
/// </summary>
/// <param name="OccurredAt">When it happened.</param>
public abstract record DomainEvent(DateTimeOffset OccurredAt) : IDomainEvent
{
    /// <inheritdoc />
    public Guid Id { get; init; } = Guid.CreateVersion7();
}
