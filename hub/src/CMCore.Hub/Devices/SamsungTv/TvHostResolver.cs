using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CMCore.Hub.Devices.SamsungTv;

public sealed class TvHostResolver(SamsungTvOptions options, ILogger<TvHostResolver> logger)
{
    private string host = options.Host;
    private string persistedHost = options.Host;
    private long nextScan;
    private static readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "cmcore-hub", "devices.json");

    public void AllowScan() => nextScan = 0;

    public async Task<string?> ResolveAsync(CancellationToken cancellationToken = default)
    {
        if (!options.IsConfigured || options.CertificateSha256.Length != 64 || !options.CertificateSha256.All(Uri.IsHexDigit)) return null;

        var subnet = GetSubnet();
        var hasMac = PhysicalAddress.TryParse(options.MacAddress, out var mac) && mac.GetAddressBytes().Length == 6;

        if (await VerifyAsync(host, cancellationToken) && (subnet is null || !hasMac || !subnet.Contains(host) || ReadNeighbors(subnet, mac!).Contains(host))) return host;

        if (subnet is null || !hasMac) return null;

        foreach (var candidate in ReadNeighbors(subnet, mac!))
        {
            if (candidate != host && await VerifyAsync(candidate, cancellationToken) && ReadNeighbors(subnet, mac!).Contains(candidate))
                return await AdoptAsync(candidate, cancellationToken);
        }

        if (Environment.TickCount64 < nextScan) return null;
        nextScan = Environment.TickCount64 + 30000;

        await Parallel.ForEachAsync(subnet.Addresses(),
            new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = cancellationToken },
            async (address, token) =>
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
                using var client = new TcpClient(AddressFamily.InterNetwork);
                try { await client.ConnectAsync(address, 8002, timeout.Token); }
                catch (SocketException) { }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            });

        foreach (var candidate in ReadNeighbors(subnet, mac!))
        {
            if (await VerifyAsync(candidate, cancellationToken) && ReadNeighbors(subnet, mac!).Contains(candidate)) return await AdoptAsync(candidate, cancellationToken);
        }

        return null;
    }

    private async Task<bool> VerifyAsync(string candidate, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(candidate, 8002, timeout.Token);
            using var ssl = new SslStream(client.GetStream(), false, (_, certificate, _, _) => certificate is not null && Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData())).Equals(options.CertificateSha256, StringComparison.OrdinalIgnoreCase));
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = candidate }, timeout.Token);
            return ssl.IsAuthenticated && ssl.IsEncrypted;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException or OperationCanceledException) { return false; }
    }

    private Subnet? GetSubnet()
    {
        if (!OperatingSystem.IsLinux() ||
            !IPAddress.TryParse(options.BroadcastAddress, out var broadcast) ||
            broadcast.AddressFamily != AddressFamily.InterNetwork) return null;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)) continue;

                foreach (var address in nic.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily != AddressFamily.InterNetwork || address.IPv4Mask is null) continue;

                    var local = Number(address.Address);
                    var mask = Number(address.IPv4Mask);
                    var first = local & mask;
                    var last = first | ~mask;
                    if (last != Number(broadcast) || last - first is < 3 or > 255) continue;
                    return new(nic.Name, first, last, local);
                }
            }
        }
        catch (NetworkInformationException ex) { logger.LogDebug(ex, "TV subnet discovery unavailable."); }
        return null;
    }

    private string[] ReadNeighbors(Subnet subnet, PhysicalAddress mac)
    {
        try
        {
            return File.ReadLines("/proc/net/arp").Skip(1)
                .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length >= 6 && parts[5] == subnet.Interface && (parts[2] is "0x2" or "0x6") && subnet.Contains(parts[0]) && PhysicalAddress.TryParse(parts[3].Replace(":", "").ToUpperInvariant(), out var found) && mac.Equals(found))
                .Select(parts => parts[0]).Distinct().ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "TV neighbor cache unavailable.");
            return [];
        }
    }

    private async Task<string> AdoptAsync(string candidate, CancellationToken cancellationToken)
    {
        if (candidate == host) return host;

        logger.LogInformation("Samsung TV rediscovered at {NewHost} (previously {OldHost}).", candidate, host);
        host = candidate;

        var temporary = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var original = await File.ReadAllTextAsync(settingsPath, cancellationToken);
            var document = JsonNode.Parse(original,
                new JsonNodeOptions { PropertyNameCaseInsensitive = true },
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document?["Devices"]?["SamsungTv"] is not JsonObject tv ||
                !string.Equals(tv["Host"]?.GetValue<string>()?.Trim(), persistedHost, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(tv["CertificateSha256"]?.GetValue<string>()?.Trim(), options.CertificateSha256, StringComparison.OrdinalIgnoreCase) ||
                !PhysicalAddress.TryParse(tv["MacAddress"]?.GetValue<string>(), out var savedMac) ||
                !PhysicalAddress.TryParse(options.MacAddress, out var configuredMac) || !savedMac.Equals(configuredMac))
            {
                logger.LogWarning("TV settings changed or are missing; using rediscovered address for this session only.");
                return host;
            }

            tv["Host"] = candidate;
            var fileOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (OperatingSystem.IsLinux()) fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(temporary, fileOptions))
            await using (var writer = new StreamWriter(stream)) 
            await writer.WriteAsync(document.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).AsMemory(), cancellationToken);

            if (!string.Equals(await File.ReadAllTextAsync(settingsPath, cancellationToken), original, StringComparison.Ordinal))
            {
                logger.LogWarning("TV settings changed while saving; using rediscovered address for this session only.");
                return host;
            }

            File.Move(temporary, settingsPath, overwrite: true);
            persistedHost = candidate;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning(ex, "Could not save rediscovered TV address; using it for this session.");
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { logger.LogDebug(ex, "TV settings temporary file cleanup failed."); }
        }
        return host;
    }

    private static uint Number(IPAddress address) => BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    private sealed record Subnet(string Interface, uint First, uint Last, uint Local)
    {
        public bool Contains(string address) => IPAddress.TryParse(address, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork && Number(ip) > First && Number(ip) < Last && Number(ip) != Local;

        public IEnumerable<IPAddress> Addresses()
        {
            for (var address = First + 1; address < Last; address++)
            {
                if (address == Local) continue;
                var bytes = new byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(bytes, address);
                yield return new IPAddress(bytes);
            }
        }
    }
}
