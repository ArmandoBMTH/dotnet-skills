using EnterprisePlatform.Modules.Orders.Domain.Orders.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterprisePlatform.Modules.Orders.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the order lines. The product is another module's: a plain column, never a foreign key into its schema.
/// </summary>
internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("order_items");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ProductName).HasMaxLength(OrderItem.ProductNameMaxLength);
        builder.Property(item => item.UnitPrice).HasPrecision(18, 2);
        builder.Ignore(item => item.Total);
    }
}
