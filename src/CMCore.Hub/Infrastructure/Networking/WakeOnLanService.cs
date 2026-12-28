using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace CMCore.Hub.Infrastructure.Networking;

public sealed class WakeOnLanService(IConfiguration configuration, ILogger<WakeOnLanService> logger)
{
    public async Task<bool> WakeAsync(string device)
    {
        var settings = configuration.GetSection($"Devices:{device}");

        if (!PhysicalAddress.TryParse(settings["MacAddress"], out var address) || !IPAddress.TryParse(settings["BroadcastAddress"], out var broadcast) || broadcast.AddressFamily != AddressFamily.InterNetwork) return false;

        var mac = address.GetAddressBytes();

        if (mac.Length != 6) return false;

        var packet = new byte[102];
        Array.Fill(packet, (byte)0xFF, 0, 6);

        for (var i = 6; i < packet.Length; i += 6) mac.CopyTo(packet, i);

        try
        {
            using var client = new UdpClient { EnableBroadcast = true };
            await client.SendAsync(packet, packet.Length, new IPEndPoint(broadcast, 9));

            return true;
        }
        catch (SocketException ex)
        {
            logger.LogWarning(ex, "Unable to wake {Device}.", device);
            return false;
        }
    }
}