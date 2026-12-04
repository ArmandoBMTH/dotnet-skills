using System.Diagnostics.Tracing;
using System.Globalization;

namespace MyApp.Observability.Diagnostics;

/// <summary>
/// Writes the warnings and errors of the OpenTelemetry SDK (export failures, dropped data) to the application logs,
/// rate-limited, so a collector that is down or misconfigured is visible in the console instead of failing silently.
/// </summary>
/// <remarks>
/// The SDK reports its own problems only through <see cref="EventSource"/> events (<c>OpenTelemetry-*</c>). This service
/// listens to them at <see cref="EventLevel.Warning"/> and above and logs each distinct event at most once per minute,
/// with the number of repetitions suppressed. Its category is excluded from the OpenTelemetry log exporter by
/// <c>AddObservability</c>, so reporting an export failure never feeds the failing exporter.
/// </remarks>
/// <param name="loggerFactory">The logger factory.</param>
/// <param name="timeProvider">The clock for the rate limit.</param>
public sealed partial class OpenTelemetryDiagnosticsLogger(ILoggerFactory loggerFactory, TimeProvider timeProvider) : IHostedService, IDisposable
{
    /// <summary>
    /// The log category of the SDK diagnostics.
    /// </summary>
    public const string CategoryName = "MyApp.Observability.OpenTelemetrySdk";

    private Listener? _listener;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _listener = new Listener(loggerFactory.CreateLogger(CategoryName), new DiagnosticsThrottle(timeProvider, TimeSpan.FromMinutes(1)));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        // Kept until disposal: the final flush on shutdown is when export failures are most likely.
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() => _listener?.Dispose();

    [LoggerMessage(Message = "OpenTelemetry {Source} reported: {Detail} ({Suppressed} similar events suppressed in the last interval)")]
    private static partial void LogSdkEvent(ILogger logger, LogLevel level, string source, string detail, long suppressed);

    private sealed class Listener : EventListener
    {
        private readonly ILogger _logger;
        private readonly DiagnosticsThrottle _throttle;

        public Listener(ILogger logger, DiagnosticsThrottle throttle)
        {
            _logger = logger;
            _throttle = throttle;
        }

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            // Called from the base constructor for existing sources too: use no field here.
            if (eventSource.Name.StartsWith("OpenTelemetry-", StringComparison.Ordinal))
            {
                EnableEvents(eventSource, EventLevel.Warning);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            // Events can arrive before the derived constructor has assigned the fields.
            if (_logger is null || _throttle is null || eventData.Level > EventLevel.Warning)
            {
                return;
            }

            if (!_throttle.ShouldReport(eventData.EventSource.Name, eventData.EventId, out long suppressed))
            {
                return;
            }

            LogLevel level = eventData.Level <= EventLevel.Error ? LogLevel.Error : LogLevel.Warning;
            if (_logger.IsEnabled(level))
            {
                // Formatted only when the entry will be written.
                string detail = Format(eventData);
                LogSdkEvent(_logger, level, eventData.EventSource.Name, detail, suppressed);
            }
        }

        private static string Format(EventWrittenEventArgs eventData)
        {
            if (string.IsNullOrEmpty(eventData.Message))
            {
                return eventData.EventName ?? eventData.EventId.ToString(CultureInfo.InvariantCulture);
            }

            string text;
            try
            {
                text = string.Format(CultureInfo.InvariantCulture, eventData.Message, eventData.Payload?.ToArray() ?? []);
            }
            catch (FormatException)
            {
                text = eventData.Message;
            }

            // The first line says what failed; the stack trace that follows belongs to the SDK, not to the application.
            int newLine = text.IndexOfAny(['\r', '\n']);
            return newLine < 0 ? text : text[..newLine];
        }
    }
}
