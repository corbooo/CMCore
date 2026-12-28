using CMCore.Hub.Devices.Common;

namespace CMCore.Hub.Devices.OpenBench;

public enum MediaAction { Previous, PlayPause, Next }
public enum MediaAvailability { Checking, Offline, NoSession, NoPlayer, Unavailable, ActionFailed, Ready }

public sealed record OpenBenchMediaSnapshot(MediaAvailability Availability, string? Playback = null, string? Player = null, string? Artist = null, string? Track = null);

public sealed class OpenBenchMediaService(OpenBenchConnection connection, OpenBenchService status)
{
    private const string Prefix = "sudo -n -u corbin /usr/local/bin/cmcore-media ";
    private readonly SemaphoreSlim gate = new(1, 1);

    public Task<OpenBenchMediaSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        RunAsync("status", cancellationToken);

    public Task<OpenBenchMediaSnapshot> ExecuteAsync(MediaAction action, CancellationToken cancellationToken) =>
        RunAsync(action switch
        {
            MediaAction.Previous => "previous",
            MediaAction.PlayPause => "play-pause",
            MediaAction.Next => "next",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        }, cancellationToken);

    private async Task<OpenBenchMediaSnapshot> RunAsync(string command, CancellationToken cancellationToken)
    {
        if (!status.Snapshot.SshReady) return new(status.Snapshot.Availability == DeviceAvailability.Checking ? MediaAvailability.Checking : MediaAvailability.Offline);

        await gate.WaitAsync(cancellationToken);
        try
        {
            var output = await connection.RunAsync(Prefix + command, cancellationToken);
            if (output is null) return new(MediaAvailability.Unavailable);

            var lines = output.Split('\n', StringSplitOptions.TrimEntries);
            return lines[0] switch
            {
                "READY" when lines.Length >= 5 => new(MediaAvailability.Ready, lines[1], lines[2], lines[3], lines[4]),
                "NO_SESSION" => new(MediaAvailability.NoSession),
                "NO_PLAYER" => new(MediaAvailability.NoPlayer),
                "ACTION_FAILED" => new(MediaAvailability.ActionFailed),
                _ => new(MediaAvailability.Unavailable)
            };
        }
        finally { gate.Release(); }
    }
}
