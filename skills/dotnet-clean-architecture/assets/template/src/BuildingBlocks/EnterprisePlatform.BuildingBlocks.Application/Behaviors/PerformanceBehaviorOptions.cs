namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Settings of <see cref="PerformanceBehavior{TRequest, TResponse}"/>.
/// </summary>
public sealed class PerformanceBehaviorOptions
{
    /// <summary>
    /// Gets or sets the duration above which a request is logged as slow. Defaults to 500 ms.
    /// </summary>
    public TimeSpan SlowRequestThreshold { get; set; } = TimeSpan.FromMilliseconds(500);
}
