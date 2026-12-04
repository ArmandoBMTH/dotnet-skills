using Microsoft.EntityFrameworkCore;

namespace MyApp.Resilience.Data;

/// <summary>
/// Maps <see cref="ProcessedOperation"/> in a <see cref="DbContext"/>.
/// </summary>
public static class ProcessedOperationModelBuilderExtensions
{
    /// <summary>
    /// Maps <see cref="ProcessedOperation"/> to <paramref name="tableName"/> with the primary key (Scope, Key), ASCII
    /// columns of bounded length and an index on the processing time for purging. Call it from
    /// <c>OnModelCreating</c> and add a migration.
    /// </summary>
    /// <remarks>
    /// On SQL Server the default collation compares keys without case: keys that differ only in case collide. Idempotency
    /// keys are usually UUIDs, where that is harmless; otherwise give the Key column a binary collation
    /// (<c>Latin1_General_100_BIN2</c>).
    /// </remarks>
    /// <param name="modelBuilder">The model builder.</param>
    /// <param name="tableName">The table name.</param>
    /// <returns>The same model builder, for chaining.</returns>
    public static ModelBuilder AddProcessedOperations(this ModelBuilder modelBuilder, string tableName = "ProcessedOperations")
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        modelBuilder.Entity<ProcessedOperation>(entity =>
        {
            entity.ToTable(tableName);
            entity.HasKey(operation => new { operation.Scope, operation.Key });
            entity.Property(operation => operation.Scope).HasMaxLength(ProcessedOperation.MaxScopeLength).IsUnicode(false);
            entity.Property(operation => operation.Key).HasMaxLength(ProcessedOperation.MaxKeyLength).IsUnicode(false);
            entity.Property(operation => operation.ProcessedAt).HasPrecision(3);
            entity.HasIndex(operation => operation.ProcessedAt);
        });
        return modelBuilder;
    }
}
