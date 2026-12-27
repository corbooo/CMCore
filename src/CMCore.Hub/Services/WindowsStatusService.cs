using System.Net.Sockets;
using System.Text.Json;
using CMCore.Hub.Models;

namespace CMCore.Hub.Services;

public enum DeviceAvailability
{
    Checking,
    Reachable,
    Unreachable,
    NotConfigured
}

public sealed record WindowsSnapshot(DeviceAvailability Availability, WindowsMetrics? Metrics = null);

public sealed class WindowsStatusService(IConfiguration configuration, SshCommandService ssh) : BackgroundService
{
    private readonly string? host = configuration["Devices:Windows:Host"];
    private readonly string user = configuration["Devices:Windows:User"] ?? "cmcore";

    private readonly string identityFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "cmcore_windows");

    private const string ProbeCommand = @"C:\ProgramData\CMCore\WindowsProbe\CMCore.WindowsProbe.exe";

    private volatile WindowsSnapshot snapshot = new(DeviceAvailability.Checking);
    public WindowsSnapshot Snapshot => snapshot;
    public DeviceAvailability Availability => Snapshot.Availability;

    private readonly SemaphoreSlim refresh = new(0, 1);
    private long fastRefreshUntil;

    public void RequestRefresh()
    {
        Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 45000);

        lock (refresh) { if (refresh.CurrentCount == 0) refresh.Release(); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            snapshot = new(DeviceAvailability.NotConfigured);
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

                var interval = Environment.TickCount64 < Interlocked.Read(ref fastRefreshUntil) ? 3 : snapshot.Availability == DeviceAvailability.Unreachable ? 60 : 15;

                await refresh.WaitAsync(TimeSpan.FromSeconds(interval), stoppingToken);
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