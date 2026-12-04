using System.Net;
using System.Net.Sockets;

namespace MyApp.Security;

/// <summary>
/// Protects outgoing HTTP calls to user-influenced URLs against server-side request forgery
/// (A01:2025, API7:2023, CWE-918).
/// </summary>
/// <remarks>
/// Use it for <see cref="HttpClient"/> instances that call webhooks, import from URLs or build previews.
/// It validates the real IP address it connects to, which also prevents DNS rebinding; blocks private
/// networks, loopback and link-local addresses (cloud metadata); and does not follow redirects.
/// </remarks>
public static class SsrfProtection
{
    /// <summary>
    /// Creates a handler that connects only to public IP addresses and does not follow redirects.
    /// </summary>
    /// <returns>A new handler for an <see cref="HttpClient"/>.</returns>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = async (context, cancellationToken) =>
        {
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
            IPAddress[] allowed = addresses.Where(IsPublicAddress).ToArray();

            // A single private address rejects the host, so that a DNS answer cannot mix in an internal target.
            if (allowed.Length == 0 || allowed.Length != addresses.Length)
            {
                throw new HttpRequestException($"Destination not allowed: {context.DnsEndPoint.Host}");
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    /// <summary>
    /// Determines whether an IP address is publicly routable.
    /// </summary>
    /// <param name="address">The address to check; IPv4-mapped IPv6 addresses are checked as IPv4.</param>
    /// <returns>
    /// <see langword="false"/> for loopback, unspecified, private, link-local, shared (CGNAT), multicast and
    /// reserved addresses; otherwise, <see langword="true"/>.
    /// </returns>
    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            // Blocked ranges: 10.0.0.0/8, 172.16.0.0/12 and 192.168.0.0/16 (private), 169.254.0.0/16
            // (link-local, cloud metadata), 100.64.0.0/10 (CGNAT), 0.0.0.0/8, 127.0.0.0/8, and
            // 224.0.0.0 and above (multicast and reserved).
            byte[] octets = address.GetAddressBytes();
            return !(octets[0] == 10
                || (octets[0] == 172 && octets[1] >= 16 && octets[1] <= 31)
                || (octets[0] == 192 && octets[1] == 168)
                || (octets[0] == 169 && octets[1] == 254)
                || (octets[0] == 100 && octets[1] >= 64 && octets[1] <= 127)
                || octets[0] == 0 || octets[0] == 127 || octets[0] >= 224);
        }

        // IsIPv6UniqueLocal covers fc00::/7.
        return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
            || address.IsIPv6UniqueLocal);
    }
}
