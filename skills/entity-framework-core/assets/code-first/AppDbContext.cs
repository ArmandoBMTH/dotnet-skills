using Microsoft.EntityFrameworkCore;

namespace MyApp.Data;

/// <summary>
/// Represents the application database session for the Code First template, where the C# model is the
/// source of truth and the schema is derived with migrations.
/// </summary>
/// <remarks>
/// Rename the context, the namespace and the <see cref="DbSet{TEntity}"/> properties to match the project.
/// </remarks>
/// <param name="options">The options for this context, including the database provider.</param>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Gets the customers.
    /// </summary>
    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>
    /// Gets the orders.
    /// </summary>
    public DbSet<Order> Orders => Set<Order>();

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Dedicated schema (SQL Server: "sales"; PostgreSQL: lowercase).
        modelBuilder.HasDefaultSchema("sales");

        // One IEntityTypeConfiguration<T> class per entity, in the Configurations folder.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    /// <inheritdoc/>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Safety net: no string or decimal is left unbounded by omission.
        // Each important property declares its own limit in its configuration
        // (see references/data-types.md and DbFieldLengths).
        configurationBuilder.Properties<string>().HaveMaxLength(DbFieldLengths.Title);
        configurationBuilder.Properties<decimal>().HavePrecision(19, 4);
        configurationBuilder.Properties<DateTime>().HavePrecision(3);
        configurationBuilder.Properties<DateTimeOffset>().HavePrecision(3);
    }
}
