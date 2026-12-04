using Microsoft.Extensions.Logging;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

// [LoggerMessage] methods cannot live in generic types, so the behaviors share this class. Requests are logged by type
// name only: their content may hold personal data.
internal static partial class BehaviorLog
{
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Request} succeeded")]
    public static partial void Succeeded(ILogger logger, string request);

    // Expected failures (validation, not found, conflict) are Information, never Error (csharp-result-pattern).
    [LoggerMessage(Level = LogLevel.Information, Message = "{Request} failed with {ErrorCode}")]
    public static partial void Failed(ILogger logger, string request, string errorCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Request} took {ElapsedMilliseconds} ms (threshold {ThresholdMilliseconds} ms)")]
    public static partial void Slow(ILogger logger, string request, double elapsedMilliseconds, double thresholdMilliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Request} completed after its idempotency record expired: it may have run twice")]
    public static partial void IdempotencyRecordExpired(ILogger logger, string request);
}
