using CMCore.Hub.Infrastructure.Preferences;
using CMCore.Hub.Devices.Common;
using CMCore.Hub.Infrastructure.Networking;

namespace CMCore.Hub.Devices.SamsungTv;

public sealed record SamsungTvSnapshot(DeviceAvailability Availability, int? Volume = null, bool Paired = false);
public sealed record TvVolumeChange(int Current, int Requested, bool NeedsConfirmation);

public sealed class SamsungTvService(SamsungTvOptions options, TvHostResolver resolver, TvRemoteClient remote, TvVolumeClient volume, WakeOnLanService wakeOnLan, ILogger<SamsungTvService> logger, RefreshPreferences preferences) : BackgroundService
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
            resolver.AllowScan();
            Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 30000);
            CompleteOperation();
        }
    }

    public async Task PairAsync()
    {
        await operation.WaitAsync();
        try
        {
            await remote.PairAsync(await RequireHostAsync());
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
            if (!options.IsConfigured || !remote.HasToken || Environment.TickCount64 < nextGroupToggle) return false;
            var host = await resolver.ResolveAsync();
            if (host is null) return false;

            nextGroupToggle = Environment.TickCount64 + 30000;
            await remote.SendKeyAsync(host, "KEY_POWER");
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
        try { await remote.SendKeyAsync(await RequireHostAsync(), key); }
        finally
        {
            if (key == "KEY_POWER") Interlocked.Exchange(ref fastRefreshUntil, Environment.TickCount64 + 30000);
            CompleteOperation();
        }
    }

    public async Task<TvVolumeChange> ChangeVolumeAsync(int value, bool relative, bool confirmed = false)
    {
        await operation.WaitAsync();
        try
        {
            var host = await RequireHostAsync();
            var current = await volume.GetAsync(host);
            var desired = Math.Clamp(relative ? current + value : value, 0, 100);
            if (!relative && !confirmed &&desired > options.SafeVolumeLimit && desired > current) { return new(current, desired, true); }

            if (desired != current) await volume.SetAsync(host, desired);
            var actual = await volume.GetAsync(host);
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
                    var host = await resolver.ResolveAsync(stoppingToken);
                    int? currentVolume = null;
                    if (host is not null)
                    {
                        try { currentVolume = await volume.GetAsync(host, stoppingToken); }
                        catch (InvalidOperationException ex) { logger.LogDebug("{Message}", ex.Message); }
                    }
                    snapshot = new(host is not null ? DeviceAvailability.Reachable : DeviceAvailability.Unreachable, currentVolume, remote.HasToken);
                }
                finally { operation.Release(); }

                preferences.NotifyRefreshed(RefreshTarget.Tv);

                var interval = Environment.TickCount64 < Interlocked.Read(ref fastRefreshUntil) ? 3 : preferences.Seconds(RefreshTarget.Tv);
                await preferences.WaitAsync(RefreshTarget.Tv, interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task<string> RequireHostAsync() => await resolver.ResolveAsync() ?? throw new InvalidOperationException("TV unavailable or certificate not verified.");
}
