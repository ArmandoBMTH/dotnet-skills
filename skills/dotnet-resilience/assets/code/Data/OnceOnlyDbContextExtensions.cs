using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MyApp.Resilience.Data;

/// <summary>
/// Saves changes at most once per operation, also when a retry, a redelivery or a lost commit acknowledgment would
/// apply them twice.
/// </summary>
public static class OnceOnlyDbContextExtensions
{
    /// <summary>
    /// Saves the pending changes of <paramref name="context"/> together with a <see cref="ProcessedOperation"/> record, in
    /// one transaction run by the context's execution strategy, unless the operation was already applied.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With a retrying execution strategy (<c>EnableRetryOnFailure</c>), a connection lost while committing leaves the
    /// outcome unknown and the strategy would run the transaction again. Here the strategy first checks whether the
    /// operation record exists: if the commit happened, it does not run the transaction again.
    /// </para>
    /// <para>
    /// Returns <see langword="false"/>, discarding the tracked changes, when the operation was applied before (a client
    /// retry, a redelivered message), including when a concurrent delivery commits first and this insert hits the
    /// primary key. The caller then answers as for the first application, for example by reading the stored result.
    /// </para>
    /// </remarks>
    /// <param name="context">A context whose model includes <see cref="ProcessedOperation"/>.</param>
    /// <param name="scope">The kind of operation, for example <c>create-order</c> (at most 100 visible ASCII characters).</param>
    /// <param name="key">The operation's key (at most 255 visible ASCII characters).</param>
    /// <param name="timeProvider">The clock for <see cref="ProcessedOperation.ProcessedAt"/>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when the changes were saved now; <see langword="false"/> when the operation had
    /// already been applied.</returns>
    public static async Task<bool> SaveChangesOnceAsync(
        this DbContext context,
        string scope,
        string key,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(scope.Length, ProcessedOperation.MaxScopeLength, nameof(scope));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, ProcessedOperation.MaxKeyLength, nameof(key));
        if (!IsVisibleAscii(scope) || !IsVisibleAscii(key))
        {
            // The columns are non-Unicode (varchar): other characters would be altered or rejected by the database.
            throw new ArgumentException("The scope and key must be visible ASCII characters.", nameof(key));
        }
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (await WasAppliedAsync(context, scope, key, cancellationToken).ConfigureAwait(false))
        {
            context.ChangeTracker.Clear();
            return false;
        }

        context.Set<ProcessedOperation>().Add(new ProcessedOperation
        {
            Scope = scope,
            Key = key,
            ProcessedAt = timeProvider.GetUtcNow(),
        });

        IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();
        try
        {
            // acceptAllChangesOnSuccess: false keeps the entities Added, so a rolled-back attempt can be replayed as is.
            await strategy.ExecuteInTransactionAsync(
                context,
                operation: static (state, token) => state.SaveChangesAsync(acceptAllChangesOnSuccess: false, token),
                verifySucceeded: (state, token) => WasAppliedAsync(state, scope, key, token),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // A concurrent delivery of the same operation may have committed first; its record is then visible.
            if (!await WasAppliedAsync(context, scope, key, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            context.ChangeTracker.Clear();
            return false;
        }

        context.ChangeTracker.AcceptAllChanges();
        return true;
    }

    /// <summary>
    /// Deletes the <see cref="ProcessedOperation"/> records older than <paramref name="processedBefore"/>. Keep records
    /// longer than any client or broker can retry or redeliver an operation.
    /// </summary>
    /// <param name="context">A context whose model includes <see cref="ProcessedOperation"/>.</param>
    /// <param name="processedBefore">The cut-off time, in UTC (PostgreSQL rejects other offsets for <c>timestamptz</c>).</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of records deleted.</returns>
    public static Task<int> PurgeProcessedOperationsAsync(
        this DbContext context,
        DateTimeOffset processedBefore,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Set<ProcessedOperation>()
            .Where(operation => operation.ProcessedAt < processedBefore)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static bool IsVisibleAscii(string value) => !value.AsSpan().ContainsAnyExceptInRange('!', '~');

    private static Task<bool> WasAppliedAsync(DbContext context, string scope, string key, CancellationToken cancellationToken) =>
        context.Set<ProcessedOperation>()
            .AsNoTracking()
            .AnyAsync(operation => operation.Scope == scope && operation.Key == key, cancellationToken);
}
