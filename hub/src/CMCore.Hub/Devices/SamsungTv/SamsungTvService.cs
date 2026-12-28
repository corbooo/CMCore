using CMCore.Hub.Infrastructure.Preferences;
using System.Net.Sockets;
using CMCore.Hub.Devices.Common;
using CMCore.Hub.Infrastructure.Networking;

namespace CMCore.Hub.Devices.SamsungTv;

public sealed record SamsungTvSnapshot(DeviceAvailability Availability, int? Volume = null, bool Paired = false);
public sealed record TvVolumeChange(int Current, int Requested, bool NeedsConfirmation);

public sealed class SamsungTvService(SamsungTvOptions options, TvRemoteClient remote, TvVolumeClient volume, WakeOnLanService wakeOnLan, ILogger<SamsungTvService> logger, RefreshPreferences preferences) : BackgroundService
{
    private volatile SamsungTvSnapshot snapshot = new(DeviceAvailability.Checking);
    public SamsungTvSnapshot Snapshot => snapshot;
    private readonly SemaphoreSlim operation = new(1, 1);
    private long fastRefreshUntil;

    public async Task<bool> WakeAsync()
    {
        await operation.WaitAsync();
        try
        {
            var sent = false;
            for (var i = 0; i < 5; i++)
            {
                sent |= await wakeOnLan.WakeAsync("SamsungTv");
                if (i < 4) await Task.Delay(1000);
            }
            return sent;
        }
        finally
        {
            Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 30000);
            CompleteOperation();
        }
    }

    public async Task PairAsync()
    {
        await operation.WaitAsync();
        try
        {
            await remote.PairAsync();
            snapshot = snapshot with { Paired = remote.HasToken };
        }
        finally { CompleteOperation(); }
    }

    private long nextGroupToggle;

    public async Task<bool> ToggleIfReachableAsync()
    {
        await operation.WaitAsync();
        try
        {
            if (!options.IsConfigured || !remote.HasToken || Environment.TickCount64 < nextGroupToggle ||
                !await IsReachableAsync(CancellationToken.None)) return false;

            // A toggle is not idempotent. Never retry an ambiguous send.
            nextGroupToggle = Environment.TickCount64 + 30000;
            await remote.SendKeyAsync("KEY_POWER");
            return true;
        }
        finally
        {
            Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 30000);
            CompleteOperation();
        }
    }

    public async Task SendKeyAsync(string key)
    {
        await operation.WaitAsync();
        try { await remote.SendKeyAsync(key); }
        finally
        {
            if (key == "KEY_POWER")
                Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 30000);
            CompleteOperation();
        }
    }

    public async Task<TvVolumeChange> ChangeVolumeAsync(int value, bool relative, bool confirmed = false)
    {
        await operation.WaitAsync();
        try
        {
            var current = await volume.GetAsync();
            var desired = Math.Clamp(relative ? current + value : value, 0, 100);
            if (!relative && !confirmed &&desired > options.SafeVolumeLimit && desired > current) { return new(current, desired, true); }

            if (desired != current) await volume.SetAsync(desired);
            var actual = await volume.GetAsync();
            snapshot = snapshot with { Volume = actual };
            return new(actual, desired, false);
        }
        finally { CompleteOperation(); }
    }

    private void CompleteOperation()
    {
        operation.Release();
        preferences.RequestRefresh(RefreshTarget.Tv);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.IsConfigured)
        {
            snapshot = new(DeviceAvailability.NotConfigured, Paired: remote.HasToken);
            preferences.NotifyRefreshed(RefreshTarget.Tv);
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await operation.WaitAsync(stoppingToken);
                try
                {
                    var reachable = await IsReachableAsync(stoppingToken);
                    int? currentVolume = null;
                    if (reachable)
                    {
                        try { currentVolume = await volume.GetAsync(stoppingToken); }
                        catch (InvalidOperationException ex) { logger.LogDebug("{Message}", ex.Message); }
                    }
                    snapshot = new(reachable ? DeviceAvailability.Reachable : DeviceAvailability.Unreachable, currentVolume, remote.HasToken);
                }
                finally { operation.Release(); }

                preferences.NotifyRefreshed(RefreshTarget.Tv);

                var interval = Environment.TickCount64 < Interlocked.Read(ref fastRefreshUntil) ? 3 : preferences.Seconds(RefreshTarget.Tv);
                await preferences.WaitAsync(RefreshTarget.Tv, interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task<bool> IsReachableAsync(CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        using var client = new TcpClient();
        try { await client.ConnectAsync(options.Host, 8002, timeout.Token); return true; }
        catch (SocketException) { return false; }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { return false; }
    }
}
