namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

/// <summary>
/// Sends commands and queries to their handlers through the behaviors (decorators) registered for them.
/// </summary>
public interface IDispatcher
{
    /// <summary>
    /// Sends a command.
    /// </summary>
    /// <typeparam name="TResponse">The value returned on success.</typeparam>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The handler's result.</returns>
    Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a query.
    /// </summary>
    /// <typeparam name="TResponse">The value returned on success.</typeparam>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The handler's result.</returns>
    Task<Result<TResponse>> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default);
}
