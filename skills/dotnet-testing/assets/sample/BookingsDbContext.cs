using Microsoft.EntityFrameworkCore;

namespace Sample.Bookings;

/// <summary>Bookings database (PostgreSQL).</summary>
/// <param name="options">Context options.</param>
public sealed class BookingsDbContext(DbContextOptions<BookingsDbContext> options) : DbContext(options)
{
    /// <summary>Gets the bookings.</summary>
    public DbSet<Booking> Bookings => Set<Booking>();

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<Booking>(booking =>
        {
            booking.Property(item => item.UserId).HasMaxLength(128);

            // The database, not the application, guarantees that a slot is booked once, also under concurrency.
            booking.HasIndex(item => new { item.RoomId, item.SlotStart }).IsUnique();
        });
    }
}
