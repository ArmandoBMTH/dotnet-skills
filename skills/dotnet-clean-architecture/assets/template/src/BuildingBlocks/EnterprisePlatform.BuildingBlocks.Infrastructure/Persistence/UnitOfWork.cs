using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EnterprisePlatform.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// The unit of work of one module's context: domain events dispatched before saving, integration events stored in the
/// module's outbox in the same transaction, and explicit transactions inside the execution strategy. Each module derives
/// a class that also implements its marker interface (<c>OrdersUnitOfWork : UnitOfWork&lt;OrdersDbContext&gt;, IOrdersUnitOfWork</c>).
/// </summary>
/// <typeparam name="TDbContext">The module's context.</typeparam>
/// <param name="db">The module's context.</param>
/// <param name="services">The request's services, to resolve domain event handlers.</param>
public abstract class UnitOfWork<TDbContext>(TDbContext db, IServiceProvider services) : IUnitOfWork
    where TDbContext : DbContext
{
    /// <inheritdoc />
    public void AddIntegrationEvent(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(OutboxMessage.From(integrationEvent));

    /// <inheritdoc />
    public async Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await DomainEventDispatcher.DispatchAsync(db, services, cancellationToken).ConfigureAwait(false);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return PersistenceErrors.Concurrency;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return PersistenceErrors.Duplicate;
        }
    }

    /// <inheritdoc />
    public Task<Result<TResponse>> ExecuteInTransactionAsync<TResponse>(
        Func<CancellationToken, Task<Result<TResponse>>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int attempt = 0;

        // Explicit transactions run inside the execution strategy, which repeats the whole block after a transient
        // failure (entity-framework-core, dotnet-resilience); a repeat starts from a clean change tracker.
        return db.Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                if (attempt++ > 0)
                {
                    db.ChangeTracker.Clear();
                }

                IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
                await using (transaction.ConfigureAwait(false))
                {
                    Result<TResponse> result = await operation(token).ConfigureAwait(false);
                    if (result.IsSuccess)
                    {
                        await transaction.CommitAsync(token).ConfigureAwait(false);
                    }

                    // A failure rolls back when the transaction is disposed without a commit.
                    return result;
                }
            },
            cancellationToken);
    }
}
