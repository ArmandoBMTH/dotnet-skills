using MyApp.Results;

namespace Sample.Bookings;

/// <summary>Expected failures of the bookings feature.</summary>
public static class BookingErrors
{
    /// <summary>The request has no room.</summary>
    public static readonly Error RoomRequired = Error.Validation("Booking.RoomRequired", "A room is required.", "roomId");

    /// <summary>The slot does not start on the hour.</summary>
    public static readonly Error SlotNotAligned = Error.Validation("Booking.SlotNotAligned", "Slots start on the hour.", "slotStart");

    /// <summary>The slot has already started.</summary>
    public static readonly Error SlotNotInFuture = Error.Validation("Booking.SlotNotInFuture", "The slot must start in the future.", "slotStart");

    /// <summary>The slot is beyond the booking window.</summary>
    public static readonly Error SlotTooFarAhead = Error.Validation("Booking.SlotTooFarAhead", "Slots can be booked up to 30 days ahead.", "slotStart");

    /// <summary>The room does not exist in the room directory.</summary>
    public static readonly Error RoomNotFound = Error.NotFound("Booking.RoomNotFound", "The room does not exist.");

    /// <summary>Another booking holds the slot.</summary>
    public static readonly Error SlotTaken = Error.Conflict("Booking.SlotTaken", "The slot is already booked.");

    /// <summary>The booking does not exist.</summary>
    public static readonly Error NotFound = Error.NotFound("Booking.NotFound", "The booking does not exist.");

    /// <summary>Only the user who booked may cancel.</summary>
    public static readonly Error NotOwner = Error.Forbidden("Booking.NotOwner", "Only the user who booked the slot can cancel it.");

    /// <summary>The slot has started and can no longer be cancelled.</summary>
    public static readonly Error AlreadyStarted = Error.Conflict("Booking.AlreadyStarted", "The slot has already started.");
}
