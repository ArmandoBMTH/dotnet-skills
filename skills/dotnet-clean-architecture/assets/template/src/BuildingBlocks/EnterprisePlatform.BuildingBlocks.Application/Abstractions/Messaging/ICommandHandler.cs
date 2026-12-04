namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

/// <summary>
/// Handles one command: loads the aggregate, calls its methods and saves through the module's unit of work.
/// </summary>
/// <typeparam name="TCommand">The command.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    /// <summary>
    /// Handles the command.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The value, or the expected errors (validation, not found, conflict, rule violations).</returns>
    Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}
