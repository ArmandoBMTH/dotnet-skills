using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using MyApp.Results;
using Npgsql;

namespace Sample.Bookings;

/// <summary>Request to book a slot.</summary>
/// <param name="RoomId">Room to book.</param>
/// <param name="SlotStart">Start of the slot.</param>
public sealed record BookSlotRequest(Guid RoomId, DateTimeOffset SlotStart);

/// <summary>A booking as returned by the API.</summary>
/// <param name="Id">Booking identifier.</param>
/// <param name="RoomId">Booked room.</param>
/// <param name="UserId">User who booked.</param>
/// <param name="SlotStart">Start of the slot, in UTC.</param>
public sealed record BookingResponse(Guid Id, Guid RoomId, string UserId, DateTimeOffset SlotStart)
{
    /// <summary>Maps a booking to its response.</summary>
    /// <param name="booking">The booking.</param>
    /// <returns>The response.</returns>
    public static BookingResponse From(Booking booking)
    {
        ArgumentNullException.ThrowIfNull(booking);
        return new BookingResponse(booking.Id, booking.RoomId, booking.UserId, booking.SlotStart);
    }
}

/// <summary>HTTP endpoints of the bookings feature.</summary>
public static class BookingEndpoints
{
    /// <summary>Maps the endpoints under <c>/api/bookings</c>; all of them require an authenticated user.</summary>
    /// <param name="app">The route builder.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapBookings(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/bookings").RequireAuthorization();
        group.MapPost("/", BookAsync);
        group.MapGet("/{id}", GetAsync);
        group.MapDelete("/{id}", CancelAsync);
        return group;
    }

    private static async Task<Results<Created<BookingResponse>, ValidationProblem, ProblemHttpResult>> BookAsync(
        BookSlotRequest request,
        ClaimsPrincipal user,
        BookingsDbContext db,
        RoomDirectoryClient rooms,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Result<Booking> created = Booking.Create(request.RoomId, UserId(user), request.SlotStart, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return Result<BookingResponse>.Failure(created.Errors).ToCreatedHttpResult(Location);
        }

        if (!await rooms.RoomExistsAsync(request.RoomId, cancellationToken))
        {
            return Result<BookingResponse>.Failure(BookingErrors.RoomNotFound).ToCreatedHttpResult(Location);
        }

        db.Bookings.Add(created.Value);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result<BookingResponse>.Failure(BookingErrors.SlotTaken).ToCreatedHttpResult(Location);
        }

        return Result.Success(BookingResponse.From(created.Value)).ToCreatedHttpResult(Location);
    }

    private static async Task<Results<Ok<BookingResponse>, ValidationProblem, ProblemHttpResult>> GetAsync(
        Guid id, BookingsDbContext db, CancellationToken cancellationToken)
    {
        Booking? booking = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return booking is null
            ? Result<BookingResponse>.Failure(BookingErrors.NotFound).ToHttpResult()
            : Result.Success(BookingResponse.From(booking)).ToHttpResult();
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> CancelAsync(
        Guid id, ClaimsPrincipal user, BookingsDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        Booking? booking = await db.Bookings.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (booking is null)
        {
            return Result.Failure(BookingErrors.NotFound).ToHttpResult();
        }

        Result allowed = booking.EnsureCanCancel(UserId(user), clock.GetUtcNow());
        if (allowed.IsSuccess)
        {
            db.Bookings.Remove(booking);
            await db.SaveChangesAsync(cancellationToken);
        }

        return allowed.ToHttpResult();
    }

    private static string Location(BookingResponse booking) => $"/api/bookings/{booking.Id}";

    // sub: inbound claim mapping is off (dotnet-owasp-security), and TestAuthHandler emits the same claim.
    private static string UserId(ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? throw new InvalidOperationException("Authenticated user without an identifier.");
}
