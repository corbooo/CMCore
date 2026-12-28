using CMCore.Hub.Devices.Windows;
using CMCore.Hub.Devices.OpenBench;
using CMCore.Hub.Devices.SamsungTv;

namespace CMCore.Hub.Devices.Common;

public sealed class DeviceGroupPowerService(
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
                RunAsync("Windows", windowsStatus.Snapshot.Availability, start, true, () => windowsPower.ExecuteAsync(start ? WindowsPowerAction.Wake : WindowsPowerAction.Sleep)),
                RunAsync("OpenBench", openBench.Snapshot.Availability, start, openBench.Snapshot.SshReady, () => openBench.ExecuteAsync(start ? OpenBenchPowerAction.Wake : OpenBenchPowerAction.Sleep)),
                RunAsync("TV", tv.Snapshot.Availability, start, tv.Snapshot.Paired, async () =>
                {
                    if (start) return await tv.WakeAsync();
                    // Dedicated off only: never fall back to a power toggle.
                    await tv.SendKeyAsync("KEY_POWEROFF");
                    return true;
                }, verifyOff: true));
            return string.Join(" · ", results);
        }
        finally { Interlocked.Exchange(ref running, 0); }
    }

    private async Task<string> RunAsync(string name, DeviceAvailability availability, bool start, bool canSleep,
        Func<Task<bool>> command, bool verifyOff = false)
    {
        if (availability == DeviceAvailability.NotConfigured || (!start && availability == DeviceAvailability.Checking)) return $"{name}: skipped";
        if (!start && availability == DeviceAvailability.Unreachable) return $"{name}: unreachable";
        if (!start && !canSleep) return $"{name}: control unavailable";

        try
        {
            if (!await command()) return $"{name}: not confirmed";
            return !start && verifyOff ? $"{name}: off requested (verify)" : $"{name}: sent";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Group power command failed for {Device}.", name);
            return $"{name}: failed";
        }
    }
}
