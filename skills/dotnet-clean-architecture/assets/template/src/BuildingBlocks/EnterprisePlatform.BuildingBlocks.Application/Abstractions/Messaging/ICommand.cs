namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

/// <summary>
/// A request that changes state, handled by exactly one <see cref="ICommandHandler{TCommand, TResponse}"/>. Commands are
/// immutable records that carry data only.
/// </summary>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
public interface ICommand<TResponse>;
