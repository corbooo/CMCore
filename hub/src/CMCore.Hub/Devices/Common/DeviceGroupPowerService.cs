using CMCore.Hub.Devices.Windows;
using CMCore.Hub.Infrastructure.Preferences;
using CMCore.Hub.Devices.OpenBench;
using CMCore.Hub.Devices.SamsungTv;

namespace CMCore.Hub.Devices.Common;

public sealed class DeviceGroupPowerService(
    RefreshPreferences preferences,
    WindowsStatusService windowsStatus,
    WindowsPowerService windowsPower,
    OpenBenchService openBench,
    SamsungTvService tv,
    ILogger<DeviceGroupPowerService> logger)
{
    private int running;

    public async Task<string> ExecuteAsync(bool start)
    {
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0) return "A group command is already running.";
        try
        {
            var results = await Task.WhenAll(
                RunAsync("Windows", async () =>
                {
                    if (windowsStatus.Availability == DeviceAvailability.NotConfigured) return false;
                    return await windowsPower.ExecuteAsync(start ? WindowsPowerAction.Wake : WindowsPowerAction.Sleep);
                }),
                RunAsync("OpenBench", async () =>
                {
                    if (openBench.Snapshot.Availability == DeviceAvailability.NotConfigured) return false;
                    if (!start && !openBench.Snapshot.SshReady)
                        await preferences.RequestRefreshAsync(RefreshTarget.OpenBench, CancellationToken.None);
                    return await openBench.ExecuteAsync(start ? OpenBenchPowerAction.Wake : OpenBenchPowerAction.Shutdown);
                }),
                RunAsync("TV", start ? tv.WakeAsync : tv.ToggleIfReachableAsync, toggle: !start));
            return string.Join(" · ", results);
        }
        finally { Interlocked.Exchange(ref running, 0); }
    }

    private async Task<string> RunAsync(string name, Func<Task<bool>> command, bool toggle = false)
    {
        try
        {
            if (!await command()) return toggle ? "TV: skipped" : $"{name}: unconfirmed";
            return toggle ? "TV: toggle sent" : $"{name}: sent";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Group power command failed for {Device}.", name);
            return $"{name}: failed";
        }
    }
}
