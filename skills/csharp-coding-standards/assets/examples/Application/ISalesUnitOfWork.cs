namespace MyApp.Sales.Application;

/// <summary>
/// Saves the changes of the sales use cases in one transaction. Repositories load and add; the unit of work saves
/// (<c>csharp-design-patterns</c>, where it also returns save conflicts as a <c>Result</c>).
/// </summary>
public interface ISalesUnitOfWork
{
    /// <summary>
    /// Saves the pending changes of the tracked aggregates.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
