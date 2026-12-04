namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

/// <summary>
/// A fact published by one module for others, declared in that module's <c>Contracts</c> project under a version folder
/// (<c>IntegrationEvents/V1</c>). Its shape is a public contract: add optional members, never rename or remove them.
/// </summary>
public interface IIntegrationEvent
{
    /// <summary>
    /// Gets the identifier of this occurrence; consumers use it to process the event once (inbox).
    /// </summary>
    Guid Id { get; }

    /// <summary>
    /// Gets when it happened.
    /// </summary>
    DateTimeOffset OccurredAt { get; }
}
