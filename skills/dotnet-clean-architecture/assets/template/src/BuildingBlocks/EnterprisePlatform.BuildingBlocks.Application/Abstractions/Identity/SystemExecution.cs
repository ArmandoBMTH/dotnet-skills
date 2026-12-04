namespace EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;

/// <summary>
/// Marks code that runs on behalf of the platform, not of a user: integration event handlers, workflows and scheduled jobs
/// that dispatch commands. Inside <see cref="Begin"/>, the authorization behavior accepts every declared permission; the
/// requests still declare one (<see cref="ISecuredRequest"/>), and HTTP requests can never enter this mode because only
/// code calls it.
/// </summary>
/// <example>
/// <code>
/// using (SystemExecution.Begin())
/// {
///     await dispatcher.SendAsync(new ExpireReservationCommand(reservationId), cancellationToken);
/// }
/// </code>
/// </example>
public static class SystemExecution
{
    private static readonly AsyncLocal<bool> s_active = new();

    /// <summary>
    /// Gets a value indicating whether the current flow runs on behalf of the platform.
    /// </summary>
    public static bool IsActive => s_active.Value;

    /// <summary>
    /// Runs the current asynchronous flow on behalf of the platform until the returned scope is disposed.
    /// </summary>
    /// <returns>The scope; dispose it when the work ends.</returns>
    public static IDisposable Begin()
    {
        bool previous = s_active.Value;
        s_active.Value = true;
        return new Scope(previous);
    }

    private sealed class Scope(bool previous) : IDisposable
    {
        public void Dispose() => s_active.Value = previous;
    }
}
