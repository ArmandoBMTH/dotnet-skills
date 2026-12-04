using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MyApp.Data.Configurations;

/// <summary>
/// Configures the mapping of <see cref="Order"/>.
/// </summary>
public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Number).HasMaxLength(DbFieldLengths.DocumentNumber);
        builder.Property(order => order.Total).HasPrecision(19, 4);
        builder.Property(order => order.PlacedAt).HasPrecision(3);
        builder.HasIndex(order => order.Number).IsUnique();
        builder.HasIndex(order => new { order.CustomerId, order.PlacedAt });
    }
}
