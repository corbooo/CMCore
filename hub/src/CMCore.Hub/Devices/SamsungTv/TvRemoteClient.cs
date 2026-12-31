using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CMCore.Hub.Devices.SamsungTv;

public sealed class TvRemoteClient(SamsungTvOptions options)
{
    private static readonly string tokenDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "cmcore-hub");
    private static readonly string tokenPath = Path.Combine(tokenDirectory, "tv-token.txt");
    private static readonly string clientName = Convert.ToBase64String(Encoding.UTF8.GetBytes("CMCore Hub"));

    private static readonly HashSet<string> AllowedKeys = new(StringComparer.Ordinal)
    {
        "KEY_POWER", "KEY_MUTE", "KEY_UP", "KEY_DOWN", "KEY_LEFT", "KEY_RIGHT",
        "KEY_ENTER", "KEY_RETURN", "KEY_HOME", "KEY_EXIT", "KEY_SOURCE", "KEY_TV",
        "KEY_CHUP", "KEY_CHDOWN", "KEY_GUIDE", "KEY_MENU"
    };

    public bool HasToken => File.Exists(tokenPath);

    public Task PairAsync(string host) => ExecuteAsync(host, null);

    public Task SendKeyAsync(string host, string key)
    {
        if (!AllowedKeys.Contains(key)) throw new ArgumentOutOfRangeException(nameof(key));
        return ExecuteAsync(host, key);
    }

    private async Task ExecuteAsync(string host, string? key)
    {
        if (!options.IsConfigured) throw new InvalidOperationException("Configure the TV host first.");
        if (options.CertificateSha256.Length != 64 || !options.CertificateSha256.All(Uri.IsHexDigit)) throw new InvalidOperationException("TV certificate fingerprint is missing or invalid.");

        var token = key is null ? null : HasToken ? (await File.ReadAllTextAsync(tokenPath)).Trim() : null;
        if (key is not null && string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Pair CMCore Hub with the TV first.");

        var query = $"name={Uri.EscapeDataString(clientName)}";
        if (!string.IsNullOrWhiteSpace(token)) query += $"&token={Uri.EscapeDataString(token)}";

        var uri = new UriBuilder("wss", host, 8002, "/api/v2/channels/samsung.remote.control") { Query = query }.Uri;
        using var socket = new ClientWebSocket();
        socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
            certificate is not null && string.Equals(Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData())),
                options.CertificateSha256, StringComparison.OrdinalIgnoreCase);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(key is null ? 45 : 12));

        try
        {
            await socket.ConnectAsync(uri, timeout.Token);

            while (true)
            {
                using var document = JsonDocument.Parse(await ReceiveAsync(socket, timeout.Token));
                var root = document.RootElement;
                if (!root.TryGetProperty("event", out var evt)) continue;
                if (evt.GetString() == "ms.channel.unauthorized") throw new InvalidOperationException("TV authorization denied. Pair again and approve the TV prompt.");
                if (evt.GetString() != "ms.channel.connect") continue;

                if (root.TryGetProperty("data", out var data) && data.TryGetProperty("token", out var returnedToken))
                {
                    var updated = returnedToken.ValueKind == JsonValueKind.String ? returnedToken.GetString() : returnedToken.GetRawText();
                    if (!string.IsNullOrWhiteSpace(updated) && updated != "null" && updated != token)
                    {
                        await SaveTokenAsync(updated, timeout.Token);
                        token = updated;
                    }
                }

                if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("The TV did not return a pairing token.");
                break;
            }

            if (key is null) return;

            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                method = "ms.remote.control",
                @params = new { Cmd = "Click", DataOfCmd = key, Option = "false", TypeOfRemote = "SendRemoteKey" }
            });
            await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, timeout.Token);
            await Task.Delay(300, timeout.Token);
        }
        catch (OperationCanceledException) { throw new InvalidOperationException("TV connection timed out."); }
        catch (WebSocketException) { throw new InvalidOperationException("TV connection failed. Check network and certificate."); }
        catch (JsonException) { throw new InvalidOperationException("TV sent an invalid response."); }
    }

    private static async Task<string> ReceiveAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException("TV closed the connection.");
            if (message.Length + result.Count > 65536) throw new InvalidOperationException("TV response is too large.");
            message.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        return Encoding.UTF8.GetString(message.ToArray());
    }

    private static async Task SaveTokenAsync(string token, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(tokenDirectory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(tokenDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var temporary = tokenPath + ".next";
        try
        {
            await File.WriteAllTextAsync(temporary, token, cancellationToken);
            if (OperatingSystem.IsLinux()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temporary, tokenPath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
