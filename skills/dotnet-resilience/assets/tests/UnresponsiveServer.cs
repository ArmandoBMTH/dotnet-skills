using System.Net;
using System.Net.Sockets;

namespace MyApp.Resilience.Tests;

/// <summary>
/// Local TCP endpoints that fail the way real servers do, without Docker: a port where nothing listens (connections are
/// refused at once) and a server that accepts connections and never answers (a hung server or a dropped network path).
/// </summary>
public sealed class UnresponsiveServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<TcpClient> _accepted = [];
    private readonly Task _acceptLoop;

    public UnresponsiveServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = AcceptAsync();
    }

    /// <summary>
    /// Gets the port of the server that accepts and never answers.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Returns a loopback port with no listener.
    /// </summary>
    /// <returns>The port number.</returns>
    public static int ClosedPort()
    {
        TcpListener probe = new(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _acceptLoop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        lock (_accepted)
        {
            _accepted.ForEach(client => client.Dispose());
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
            lock (_accepted)
            {
                _accepted.Add(client);
            }
        }
    }
}
