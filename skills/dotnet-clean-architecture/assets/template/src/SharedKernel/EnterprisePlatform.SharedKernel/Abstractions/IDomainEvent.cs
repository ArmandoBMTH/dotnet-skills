namespace EnterprisePlatform.SharedKernel.Abstractions;

/// <summary>
/// Something that happened inside one aggregate and matters to the same module. It never leaves the module: other
/// modules learn about it through an integration event published by a domain event handler.
/// </summary>
public interface IDomainEvent
{
    /// <summary>
    /// Gets the identifier of this occurrence.
    /// </summary>
    Guid Id { get; }

    /// <summary>
    /// Gets when it happened, from the clock the application passed to the aggregate.
    /// </summary>
    DateTimeOffset OccurredAt { get; }
}
