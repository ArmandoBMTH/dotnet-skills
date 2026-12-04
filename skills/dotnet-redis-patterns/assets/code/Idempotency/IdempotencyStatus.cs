namespace MyApp.Redis.Idempotency;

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
    /// Another request with the same key is running: answer 409 (HTTP) or retry the message later.
    /// </summary>
    InProgress,

    /// <summary>
    /// The operation already completed: return the stored response instead of running it again.
    /// </summary>
    Completed,

    /// <summary>
    /// The key was used with a different request: answer 422 (HTTP) or dead-letter the message.
    /// </summary>
    KeyReused,
}
