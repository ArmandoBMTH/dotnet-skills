using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;

namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;

/// <summary>
/// Saves one module's changes atomically. Each module declares its own marker interface (<c>IOrdersUnitOfWork</c>) so
/// handlers always get the unit of work of their module's database schema.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Queues an integration event in this module's outbox; it is stored by the next <see cref="SaveChangesAsync"/> and
    /// published only after that transaction commits.
    /// </summary>
    /// <param name="integrationEvent">The event.</param>
    void AddIntegrationEvent(IIntegrationEvent integrationEvent);

    /// <summary>
    /// Dispatches the domain events raised by tracked aggregates, then saves every change and queued integration event in
    /// one transaction.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success, <see cref="PersistenceErrors.Concurrency"/> when an aggregate changed since it was read, or
    /// <see cref="PersistenceErrors.Duplicate"/> when a unique index rejected the change. Other failures throw.
    /// </returns>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an operation that saves more than once inside one transaction, retried as a whole on transient failures. The
    /// transaction commits only when the result is a success.
    /// </summary>
    /// <typeparam name="TResponse">The value returned on success.</typeparam>
    /// <param name="operation">
    /// The operation; it may run more than once, so it must not call other systems. When the outcome of a commit is
    /// unknown (a lost acknowledgment), it runs again: give such commands an idempotency key, or a unique business key on
    /// the rows they create (a repeat is <see cref="PersistenceErrors.Duplicate"/>).
    /// </param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The operation's result.</returns>
    Task<Result<TResponse>> ExecuteInTransactionAsync<TResponse>(
        Func<CancellationToken, Task<Result<TResponse>>> operation,
        CancellationToken cancellationToken = default);
}
