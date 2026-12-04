using EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence.Converters;
using EnterprisePlatform.Modules.Orders.Domain.Orders;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Enumerations;
using EnterprisePlatform.Modules.Orders.Domain.Orders.ValueObjects;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterprisePlatform.Modules.Orders.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the order aggregate: the address as a complex type in the same row, the status by identifier.
/// </summary>
internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).HasConversion(id => id.Value, value => new OrderId(value));
        builder.Property(order => order.CustomerId).HasMaxLength(Order.CustomerIdMaxLength);
        builder.HasIndex(order => order.CustomerId);
        builder.Property(order => order.Status).HasConversion(new EnumerationConverter<OrderStatus>());
        builder.ComplexProperty(order => order.ShippingAddress, address =>
        {
            address.Property(value => value.Street).HasMaxLength(ShippingAddress.LineMaxLength);
            address.Property(value => value.City).HasMaxLength(ShippingAddress.LineMaxLength);
            address.Property(value => value.PostalCode).HasMaxLength(ShippingAddress.PostalCodeMaxLength);
            address.Property(value => value.CountryCode).HasMaxLength(2).IsFixedLength();
        });
        builder.HasMany(order => order.Items).WithOne().HasForeignKey("OrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(order => order.Total);
    }
}
