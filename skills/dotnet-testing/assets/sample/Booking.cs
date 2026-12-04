using MyApp.Results;

namespace Sample.Bookings;

/// <summary>A one-hour slot of a meeting room reserved by a user.</summary>
public sealed class Booking
{
    /// <summary>Length of every slot.</summary>
    public static readonly TimeSpan SlotLength = TimeSpan.FromHours(1);

    /// <summary>How far ahead a slot can be booked.</summary>
    public static readonly TimeSpan BookingWindow = TimeSpan.FromDays(30);

    private Booking(Guid id, Guid roomId, string userId, DateTimeOffset slotStart)
    {
        Id = id;
        RoomId = roomId;
        UserId = userId;
        SlotStart = slotStart;
    }

    /// <summary>Gets the booking identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the booked room.</summary>
    public Guid RoomId { get; private set; }

    /// <summary>Gets the user who booked the slot.</summary>
    public string UserId { get; private set; }

    /// <summary>Gets the start of the slot, in UTC.</summary>
    public DateTimeOffset SlotStart { get; private set; }

    /// <summary>Books a slot, checking every rule and reporting all the rules it breaks.</summary>
    /// <param name="roomId">Room to book.</param>
    /// <param name="userId">User who books.</param>
    /// <param name="slotStart">Start of the slot, in any offset; stored in UTC.</param>
    /// <param name="now">Current instant, from the application's <see cref="TimeProvider"/>.</param>
    /// <returns>The booking, or validation errors.</returns>
    public static Result<Booking> Create(Guid roomId, string userId, DateTimeOffset slotStart, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        DateTimeOffset start = slotStart.ToUniversalTime();
        List<Error> errors = [];
        if (roomId == Guid.Empty)
        {
            errors.Add(BookingErrors.RoomRequired);
        }

        if (start.Ticks % SlotLength.Ticks != 0)
        {
            errors.Add(BookingErrors.SlotNotAligned);
        }

        if (start <= now)
        {
            errors.Add(BookingErrors.SlotNotInFuture);
        }
        else if (start > now + BookingWindow)
        {
            errors.Add(BookingErrors.SlotTooFarAhead);
        }

        return errors.Count > 0
            ? Result<Booking>.Failure(errors)
            : new Booking(Guid.CreateVersion7(now), roomId, userId, start);
    }

    /// <summary>Checks that the user may cancel the booking now.</summary>
    /// <param name="userId">User who asks to cancel.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, <c>Forbidden</c> for another user, or <c>Conflict</c> once the slot has started.</returns>
    public Result EnsureCanCancel(string userId, DateTimeOffset now)
    {
        if (!string.Equals(userId, UserId, StringComparison.Ordinal))
        {
            return BookingErrors.NotOwner;
        }

        return now >= SlotStart ? BookingErrors.AlreadyStarted : Result.Success();
    }
}
