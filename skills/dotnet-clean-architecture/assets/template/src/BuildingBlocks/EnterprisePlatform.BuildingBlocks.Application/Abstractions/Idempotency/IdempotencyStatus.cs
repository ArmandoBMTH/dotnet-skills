namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;

/// <summary>
/// The outcome of starting an operation under an idempotency key.
/// </summary>
public enum IdempotencyStatus
{
    /// <summary>
    /// The key was new: this caller runs the operation and must complete or abandon it.
    /// </summary>
    Started,

    /// <summary>
    /// Another request with the same key is running.
    /// </summary>
    InProgress,

    /// <summary>
    /// The operation already completed: the stored response is returned instead of running it again.
    /// </summary>
    Completed,

    /// <summary>
    /// The key was used with a different request.
    /// </summary>
    KeyReused,
}
