namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

/// <summary>
/// A request that reads state without changing it, handled by exactly one <see cref="IQueryHandler{TQuery, TResponse}"/>.
/// </summary>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
public interface IQuery<TResponse>;
