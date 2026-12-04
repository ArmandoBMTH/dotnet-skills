namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;

/// <summary>
/// Handles one query, usually through a reader interface implemented by the module's infrastructure.
/// </summary>
/// <typeparam name="TQuery">The query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    /// <summary>
    /// Handles the query.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The value, or the expected errors.</returns>
    Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}
