using System.Data.Common;
using System.Net;
using System.Net.Sockets;
using Polly.Timeout;

namespace MyApp.Resilience.Pipelines;

/// <summary>
/// Classifies exceptions as transient (worth retrying after a delay) or permanent.
/// </summary>
/// <remarks>
/// Permanent failures (invalid input, authentication, "not found", a bug) fail the same way on every attempt: retrying
/// them only adds load and latency. Combine these checks with the exceptions of the client library in use, for example
/// <c>exception =&gt; TransientFailures.IsNetworkFailure(exception) || exception is RedisConnectionException or RedisTimeoutException</c>.
/// </remarks>
public static class TransientFailures
{
    /// <summary>
    /// Returns whether <paramref name="exception"/>, or an exception it wraps, is a connection or timeout failure:
    /// <see cref="SocketException"/>, <see cref="TimeoutException"/>, <see cref="TimeoutRejectedException"/>, an
    /// <see cref="IOException"/> caused by a socket, an <see cref="HttpRequestException"/> without a status code or with
    /// 408, 429 or 5xx, or a <see cref="DbException"/> whose provider reports <see cref="DbException.IsTransient"/>.
    /// </summary>
    /// <remarks>
    /// A cancellation is never transient (the caller gave up), except the <see cref="HttpClient.Timeout"/> of a client.
    /// <see cref="DbException.IsTransient"/> is implemented by Npgsql; Microsoft.Data.SqlClient leaves it
    /// <see langword="false"/>, so SQL Server errors are classified by number in the EF Core execution strategy instead.
    /// </remarks>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> when a later attempt can succeed.</returns>
    public static bool IsNetworkFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is OperationCanceledException)
            {
                // A cancellation stops here, whatever it interrupted (a socket read wraps an IOException); only
                // HttpClient.Timeout, which wraps a TimeoutException, counts as a failure of the dependency.
                return current.InnerException is TimeoutException;
            }

            bool transient = current switch
            {
                SocketException or TimeoutException or TimeoutRejectedException => true,
                IOException { InnerException: SocketException } => true,
                HttpRequestException { StatusCode: null } => current.InnerException is null or SocketException or IOException,
                HttpRequestException { StatusCode: { } status } => IsTransientStatus(status),
                DbException database => database.IsTransient,
                _ => false,
            };
            if (transient)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransientStatus(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500;
}
