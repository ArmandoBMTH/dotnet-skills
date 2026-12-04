namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;

/// <summary>
/// Marks a command that runs once per idempotency key (<see cref="Behaviors.IdempotencyBehavior{TRequest, TResponse}"/>):
/// a repeated request returns the first response. The key comes from the client's <c>Idempotency-Key</c> header,
/// validated at the boundary (16 to 64 characters of <c>[A-Za-z0-9_-]</c>).
/// </summary>
public interface IIdempotentCommand
{
    /// <summary>
    /// Gets the idempotency key.
    /// </summary>
    string IdempotencyKey { get; }
}
