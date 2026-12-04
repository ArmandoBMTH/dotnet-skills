namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Settings of <see cref="IdempotencyBehavior{TRequest, TResponse}"/>.
/// </summary>
public sealed class IdempotencyBehaviorOptions
{
    /// <summary>
    /// Gets or sets how long a key stays in progress if the instance dies before completing it. Defaults to 1 minute; keep
    /// it above the longest command.
    /// </summary>
    public TimeSpan ProcessingTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets or sets how long duplicates are recognized. Defaults to 24 hours.
    /// </summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromHours(24);
}
