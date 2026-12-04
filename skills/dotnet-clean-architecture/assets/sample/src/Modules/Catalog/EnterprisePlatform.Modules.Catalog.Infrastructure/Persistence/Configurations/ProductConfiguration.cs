using EnterprisePlatform.Modules.Catalog.Domain.Products;
using EnterprisePlatform.Modules.Catalog.Domain.Products.ValueObjects;
using EnterprisePlatform.SharedKernel.Results;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterprisePlatform.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the product aggregate to the catalog schema.
/// </summary>
internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(product => product.Id);
        builder.Property(product => product.Id).HasConversion(id => id.Value, value => new ProductId(value));
        builder.Property(product => product.Sku)
            .HasConversion(sku => sku.Value, value => FromColumn(value))
            .HasMaxLength(32);
        builder.HasIndex(product => product.Sku).IsUnique();
        builder.Property(product => product.Name).HasMaxLength(Product.NameMaxLength);
        builder.Property(product => product.Price).HasPrecision(18, 2);
    }

    // Values were validated before they were stored: a failure here means the data was changed outside the module.
    private static Sku FromColumn(string value) =>
        Sku.Create(value).Match(sku => sku, _ => throw new InvalidOperationException($"The stored SKU '{value}' is invalid."));
}
