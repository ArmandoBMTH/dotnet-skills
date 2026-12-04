namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;

/// <summary>
/// Marks a command whose handler saves more than once and needs one transaction around all of it
/// (<see cref="Behaviors.TransactionBehavior{TCommand, TResponse}"/>). Most handlers save once and do not need it.
/// </summary>
/// <typeparam name="TUnitOfWork">The module's unit of work, for example <c>IOrdersUnitOfWork</c>.</typeparam>
public interface ITransactionalCommand<TUnitOfWork>
    where TUnitOfWork : IUnitOfWork;
