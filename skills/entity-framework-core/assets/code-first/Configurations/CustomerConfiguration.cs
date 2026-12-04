using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MyApp.Data.Configurations;

/// <summary>
/// Configures the mapping of <see cref="Customer"/>.
/// </summary>
/// <remarks>
/// There is no <c>ToTable("...")</c>: the table name comes from the DbSet and the provider convention
/// (SQL Server: Customers; PostgreSQL with UseSnakeCaseNamingConvention: customers). An explicit name with
/// <c>ToTable</c> overrides the naming convention.
/// </remarks>
public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Name).HasMaxLength(DbFieldLengths.OrganizationName);
        builder.Property(customer => customer.AccountNumber).HasMaxLength(DbFieldLengths.AccountNumber).IsUnicode(false);

        // RFC 5321 limits an email address to 254 characters.
        builder.Property(customer => customer.Email).HasMaxLength(DbFieldLengths.Email).IsUnicode(false);
        builder.HasIndex(customer => customer.AccountNumber).IsUnique();

        builder.HasMany(customer => customer.Orders)
               .WithOne(order => order.Customer)
               .HasForeignKey(order => order.CustomerId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
