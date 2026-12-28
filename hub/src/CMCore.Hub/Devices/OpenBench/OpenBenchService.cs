using CMCore.Hub.Infrastructure.Preferences;
using CMCore.Hub.Devices.Common;
using CMCore.Hub.Infrastructure.Networking;
using System.Net.Sockets;

namespace CMCore.Hub.Devices.OpenBench;

public enum OpenBenchPowerAction { Wake, Sleep, Restart, Shutdown }

public sealed record OpenBenchSnapshot(DeviceAvailability Availability, bool SshReady = false, OpenBenchMetrics? Metrics = null);

public sealed class OpenBenchService(OpenBenchConnection connection, WakeOnLanService wakeOnLan, RefreshPreferences preferences) : BackgroundService
{
    private readonly string? host = connection.Host;

    private readonly OpenBenchProbe probe = new();
    private volatile OpenBenchSnapshot snapshot = new(DeviceAvailability.Checking);
    public OpenBenchSnapshot Snapshot => snapshot;

    private long fastRefreshUntil;
    private int actionInProgress;

    public async Task<bool> ExecuteAsync(OpenBenchPowerAction action)
    {
        var wake = action == OpenBenchPowerAction.Wake;
        if (string.IsNullOrWhiteSpace(host) || (!wake && !Snapshot.SshReady) || Interlocked.CompareExchange(ref actionInProgress, 1, 0) != 0) return false;

        try
        {
            if (wake) return await wakeOnLan.WakeAsync("OpenBench");

            var command = action switch
            {
                OpenBenchPowerAction.Sleep => "sudo -n /usr/bin/systemctl suspend",
                OpenBenchPowerAction.Restart => "sudo -n /usr/bin/systemctl reboot",
                OpenBenchPowerAction.Shutdown => "sudo -n /usr/bin/systemctl poweroff",
                _ => throw new ArgumentOutOfRangeException(nameof(action))
            };
            return await connection.RunAsync(command, CancellationToken.None) is not null;
        }
        finally { CompleteAction(); }
    }

    private void CompleteAction()
    {
        Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 45000);
        preferences.RequestRefresh(RefreshTarget.OpenBench);
        Interlocked.Exchange(ref actionInProgress, 0);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            snapshot = new(DeviceAvailability.NotConfigured);
            preferences.NotifyRefreshed(RefreshTarget.OpenBench);
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var command = OpenBenchProbe.Command.Replace("\r\n", "\n");
                var output = await connection.RunAsync(command, stoppingToken);
                if (output is not null) snapshot = new(DeviceAvailability.Reachable, true, probe.Parse(output));
                else
                {
                    // Optional telemetry failure must not disable otherwise working SSH power controls.
                    probe.Reset();
                    var reachable = await CanReachSshAsync(host, stoppingToken);
                    var authenticated = reachable && await connection.RunAsync("true", stoppingToken) is not null;
                    snapshot = new(reachable ? DeviceAvailability.Reachable : DeviceAvailability.Unreachable, authenticated);
                }

                preferences.NotifyRefreshed(RefreshTarget.OpenBench);

                var seconds = preferences.Seconds(RefreshTarget.OpenBench);
                var interval = Environment.TickCount64 < Interlocked.Read(ref fastRefreshUntil) ? 3
                    : seconds == 0 ? 0
                    : snapshot.Availability == DeviceAvailability.Unreachable
                        ? Math.Max(30, seconds)
                        : seconds;

                await preferences.WaitAsync(RefreshTarget.OpenBench, interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private static async Task<bool> CanReachSshAsync(string host, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var client = new TcpClient();

        try
        {
            await client.ConnectAsync(host, 22, timeout.Token);
            return true;
        }
        catch (SocketException) { return false; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
    }
}
