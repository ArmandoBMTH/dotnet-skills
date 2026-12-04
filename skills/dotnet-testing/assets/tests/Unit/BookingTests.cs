using MyApp.Results;
using MyApp.Results.Testing;

namespace Sample.Bookings.Tests.Unit;

// Unit tests cover the rules with branches and boundaries: alignment, the booking window and who may
// cancel. Not tested on purpose: property getters, the private constructor, error description texts
// (they are copy, not behavior) and anything that needs the database (see the integration tests).
public sealed class BookingTests
{
    private static readonly DateTimeOffset s_now = new(2030, 1, 7, 9, 15, 0, TimeSpan.Zero);
    private static readonly Guid s_roomId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Fact]
    public void Create_SlotWithLocalOffset_StoresTheSameInstantInUtc()
    {
        // PostgreSQL timestamptz columns accept only UTC offsets through Npgsql: this catches a 500 in production.
        DateTimeOffset localSlot = new(2030, 1, 7, 12, 0, 0, TimeSpan.FromHours(2));

        Booking booking = Booking.Create(s_roomId, "user-1", localSlot, s_now).ShouldBeSuccess();

        Assert.Equal(TimeSpan.Zero, booking.SlotStart.Offset);
        Assert.Equal(localSlot, booking.SlotStart);
    }

    [Theory]
    [InlineData(30, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 1)]
    public void Create_SlotNotOnTheHour_FailsWithSlotNotAligned(int minutes, int seconds, int milliseconds)
    {
        DateTimeOffset slot = new DateTimeOffset(2030, 1, 7, 11, 0, 0, TimeSpan.Zero)
            .AddMinutes(minutes).AddSeconds(seconds).AddMilliseconds(milliseconds);

        Booking.Create(s_roomId, "user-1", slot, s_now).ShouldFailWith(BookingErrors.SlotNotAligned);
    }

    [Fact]
    public void Create_SlotThatStartsExactlyNow_FailsWithSlotNotInFuture()
    {
        DateTimeOffset onTheHour = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

        Booking.Create(s_roomId, "user-1", onTheHour, onTheHour).ShouldFailWith(BookingErrors.SlotNotInFuture);
    }

    [Fact]
    public void Create_SlotAtTheEndOfTheBookingWindow_Succeeds()
    {
        DateTimeOffset now = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

        Booking.Create(s_roomId, "user-1", now + Booking.BookingWindow, now).ShouldBeSuccess();
    }

    [Fact]
    public void Create_SlotOneHourBeyondTheBookingWindow_FailsWithSlotTooFarAhead()
    {
        DateTimeOffset now = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

        Booking.Create(s_roomId, "user-1", now + Booking.BookingWindow + Booking.SlotLength, now)
            .ShouldFailWith(BookingErrors.SlotTooFarAhead);
    }

    [Fact]
    public void Create_SeveralBrokenRules_ReportsAllOfThem()
    {
        // The form shows every problem at once instead of one per submission.
        Result<Booking> result = Booking.Create(Guid.Empty, "user-1", s_now.AddMinutes(-5), s_now);

        result.ToResult().ShouldFailWithCodes("Booking.RoomRequired", "Booking.SlotNotAligned", "Booking.SlotNotInFuture");
    }

    [Fact]
    public void EnsureCanCancel_OwnerBeforeTheSlot_Succeeds()
    {
        Booking booking = Booking.Create(s_roomId, "user-1", s_now.AddMinutes(45), s_now).ShouldBeSuccess();

        booking.EnsureCanCancel("user-1", s_now).ShouldBeSuccess();
    }

    [Fact]
    public void EnsureCanCancel_AnotherUser_FailsWithNotOwner()
    {
        Booking booking = Booking.Create(s_roomId, "user-1", s_now.AddMinutes(45), s_now).ShouldBeSuccess();

        booking.EnsureCanCancel("user-2", s_now).ShouldFailWith(BookingErrors.NotOwner);
    }

    [Fact]
    public void EnsureCanCancel_OwnerWhenTheSlotStarts_FailsWithAlreadyStarted()
    {
        Booking booking = Booking.Create(s_roomId, "user-1", s_now.AddMinutes(45), s_now).ShouldBeSuccess();

        booking.EnsureCanCancel("user-1", booking.SlotStart).ShouldFailWith(BookingErrors.AlreadyStarted);
    }
}
