using CMCore.Hub.Infrastructure.Preferences;
using CMCore.Hub.Devices.Common;
using CMCore.Hub.Infrastructure.Networking;
using System.Net.Sockets;
using System.Text.Json;

namespace CMCore.Hub.Devices.Windows;

public sealed record WindowsSnapshot(DeviceAvailability Availability, WindowsMetrics? Metrics = null);

public sealed class WindowsStatusService(IConfiguration configuration, SshCommandService ssh, RefreshPreferences preferences) : BackgroundService
{
    private readonly string? host = configuration["Devices:Windows:Host"];
    private readonly string user = configuration["Devices:Windows:User"] ?? "cmcore";

    private readonly string identityFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "cmcore_windows");

    private const string ProbeCommand = @"C:\ProgramData\CMCore\WindowsProbe\CMCore.WindowsProbe.exe";

    private volatile WindowsSnapshot snapshot = new(DeviceAvailability.Checking);
    public WindowsSnapshot Snapshot => snapshot;
    public DeviceAvailability Availability => Snapshot.Availability;

    private long fastRefreshUntil;

    public void RequestRefresh()
    {
        Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 45000);

        preferences.RequestRefresh(RefreshTarget.Windows);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            snapshot = new(DeviceAvailability.NotConfigured);
            preferences.NotifyRefreshed(RefreshTarget.Windows);
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var metrics = await ReadMetricsAsync(host, stoppingToken);

                if (metrics is not null) { snapshot = new(DeviceAvailability.Reachable, metrics); }
                else
                {
                    var reachable = await ProbeAsync(host, stoppingToken);
                    snapshot = new(reachable ? DeviceAvailability.Reachable : DeviceAvailability.Unreachable);
                }

                preferences.NotifyRefreshed(RefreshTarget.Windows);

                var seconds = preferences.Seconds(RefreshTarget.Windows);
                var interval = Environment.TickCount64 < Interlocked.Read(ref fastRefreshUntil) ? 3
                    : seconds == 0 ? 0
                    : snapshot.Availability == DeviceAvailability.Unreachable
                        ? Math.Max(60, seconds)
                        : seconds;

                await preferences.WaitAsync(RefreshTarget.Windows, interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task<WindowsMetrics?> ReadMetricsAsync(string host, CancellationToken cancellationToken)
    {
        var output = await ssh.RunAsync(host, user, identityFile, ProbeCommand, cancellationToken);

        if (string.IsNullOrWhiteSpace(output)) return null;

        try
        {
            var metrics = JsonSerializer.Deserialize<WindowsMetrics>(output);
            return metrics is not null && metrics.TotalMemory > 0 ? metrics : null;
        }
        catch (JsonException) { return null; }
    }

    private static async Task<bool> ProbeAsync(string host, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        using var client = new TcpClient();

        try
        {
            await client.ConnectAsync(host, 22, timeout.Token);
            return true;
        }
        catch (SocketException) { return false; }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { return false; }
    }
}