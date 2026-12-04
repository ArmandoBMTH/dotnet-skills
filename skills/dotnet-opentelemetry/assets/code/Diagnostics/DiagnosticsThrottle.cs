using System.Collections.Concurrent;

namespace MyApp.Observability.Diagnostics;

/// <summary>
/// Lets the same diagnostic event through at most once per interval and counts the repetitions it suppressed, so a
/// failing exporter produces one warning per minute instead of one per batch.
/// </summary>
/// <param name="timeProvider">The clock.</param>
/// <param name="interval">The minimum time between two reports of the same event.</param>
public sealed class DiagnosticsThrottle(TimeProvider timeProvider, TimeSpan interval)
{
    private readonly ConcurrentDictionary<(string Source, int EventId), Entry> _entries = new();

    /// <summary>
    /// Decides whether an occurrence of an event is reported now.
    /// </summary>
    /// <param name="source">The name of the event source.</param>
    /// <param name="eventId">The event identifier.</param>
    /// <param name="suppressed">The number of occurrences suppressed since the last report.</param>
    /// <returns><see langword="true"/> when the occurrence must be reported.</returns>
    public bool ShouldReport(string source, int eventId, out long suppressed)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        Entry entry = _entries.GetOrAdd((source, eventId), static _ => new Entry());
        lock (entry)
        {
            if (entry.LastReported is DateTimeOffset last && now - last < interval)
            {
                entry.Suppressed++;
                suppressed = 0;
                return false;
            }

            entry.LastReported = now;
            suppressed = entry.Suppressed;
            entry.Suppressed = 0;
            return true;
        }
    }

    private sealed class Entry
    {
        public DateTimeOffset? LastReported { get; set; }

        public long Suppressed { get; set; }
    }
}
