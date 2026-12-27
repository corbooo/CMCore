using System.Net.Sockets;

namespace CMCore.Hub.Services;

public sealed record OpenBenchSnapshot(DeviceAvailability Availability, bool SshReady = false);

public sealed class OpenBenchService(IConfiguration configuration, SshCommandService ssh, WakeOnLanService wakeOnLan) : BackgroundService
{
    private readonly string? host = configuration["Devices:OpenBench:Host"];
    private readonly string user = configuration["Devices:OpenBench:User"] ?? "cmcore";
    private readonly string identityFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "cmcore_openbench");

    private volatile OpenBenchSnapshot snapshot = new(DeviceAvailability.Checking);
    public OpenBenchSnapshot Snapshot => snapshot;

    private readonly SemaphoreSlim refresh = new(0, 1);
    private long fastRefreshUntil;
    private int actionInProgress;

    public async Task<bool> WakeAsync()
    {
        if (Snapshot.Availability != DeviceAvailability.Unreachable ||
            Interlocked.CompareExchange(ref actionInProgress, 1, 0) != 0) return false;

        try { return await wakeOnLan.WakeAsync("OpenBench"); }
        finally { CompleteAction(); }
    }

    public async Task<bool> ShutdownAsync()
    {
        if (string.IsNullOrWhiteSpace(host) || !Snapshot.SshReady ||
            Interlocked.CompareExchange(ref actionInProgress, 1, 0) != 0) return false;

        try { return await ssh.RunAsync(host, user, identityFile, "sudo -n /usr/bin/systemctl poweroff", CancellationToken.None) is not null; }
        finally { CompleteAction(); }
    }

    private void CompleteAction()
    {
        Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 45000);
        lock (refresh) { if (refresh.CurrentCount == 0) refresh.Release(); }
        Interlocked.Exchange(ref actionInProgress, 0);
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
                var authenticated = await ssh.RunAsync(host, user, identityFile, "true", stoppingToken) is not null;
                if (authenticated) snapshot = new(DeviceAvailability.Reachable, true);
                else
                {
                    var reachable = await CanReachSshAsync(host, stoppingToken);
                    snapshot = new(reachable ? DeviceAvailability.Reachable : DeviceAvailability.Unreachable);
                }

                var interval = Environment.TickCount64 < Interlocked.Read(ref fastRefreshUntil) ? 3 :
                    snapshot.Availability == DeviceAvailability.Unreachable ? 30 : 15;

                await refresh.WaitAsync(TimeSpan.FromSeconds(interval), stoppingToken);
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
