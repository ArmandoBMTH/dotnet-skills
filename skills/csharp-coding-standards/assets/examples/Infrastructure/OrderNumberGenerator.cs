using System.Globalization;
using System.Text;

namespace MyApp.Sales.Infrastructure;

/// <summary>
/// Generates human-readable order numbers that are unique within the process.
/// </summary>
/// <param name="timeProvider">The clock that defines the current day.</param>
public sealed class OrderNumberGenerator(TimeProvider timeProvider)
{
    private const string Prefix = "SO";

    private static readonly CompositeFormat s_numberFormat = CompositeFormat.Parse("{0}-{1:yyyyMMdd}-{2:D6}");

    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly Lock _gate = new();
    private DateOnly _currentDay;
    private int _sequence;

    /// <summary>
    /// Returns the next order number, for example <c>SO-20261202-000042</c>.
    /// </summary>
    /// <returns>A new order number.</returns>
    public string Next()
    {
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        int sequence;

        lock (_gate)
        {
            // The sequence restarts every UTC day so that numbers stay short; the date in
            // the number keeps them unique across days.
            DateOnly today = DateOnly.FromDateTime(now);
            if (today != _currentDay)
            {
                _currentDay = today;
                _sequence = 0;
            }

            sequence = ++_sequence;
        }

        return string.Format(CultureInfo.InvariantCulture, s_numberFormat, Prefix, now, sequence);
    }
}
