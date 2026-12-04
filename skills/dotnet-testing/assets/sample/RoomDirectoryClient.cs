using System.Net;

namespace Sample.Bookings;

/// <summary>Client of the room directory, a service owned by another team.</summary>
/// <param name="httpClient">Client configured with the directory's base address.</param>
public sealed class RoomDirectoryClient(HttpClient httpClient)
{
    /// <summary>Checks whether a room exists.</summary>
    /// <param name="roomId">Room identifier.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns><see langword="true"/> when the directory knows the room.</returns>
    public async Task<bool> RoomExistsAsync(Guid roomId, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await httpClient.GetAsync(new Uri($"rooms/{roomId}", UriKind.Relative), cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }
}
