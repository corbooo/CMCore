using System.Runtime.InteropServices;
using CMCore.Hub.Models;

namespace CMCore.Hub.Services;

public sealed class HostStatusService
{
    public HostStatus GetStatus()
    {
        var root = Path.GetPathRoot(AppContext.BaseDirectory);
        var drive = root is null ? null : new DriveInfo(root);

        return new HostStatus(
            Environment.MachineName,
            RuntimeInformation.ProcessArchitecture.ToString(),
            GetTemperature(),
            GetAvailableMemory(),
            drive?.AvailableFreeSpace / 1073741824d,
            TimeSpan.FromMilliseconds(Environment.TickCount64)
        );
    }

    private static double? GetTemperature()
    {
        const string path = "/sys/class/thermal/thermal_zone0/temp";

        if (!File.Exists(path)) return null;

        return double.TryParse(File.ReadAllText(path), out var value) ? value / 1000 : null;
    }

    private static double? GetAvailableMemory()
    {
        const string path = "/proc/meminfo";

        if (!File.Exists(path)) return null;

        var line = File.ReadLines(path).FirstOrDefault(x => x.StartsWith("MemAvailable:"));

        if (line is null) return null;

        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return parts.Length > 1 && double.TryParse(parts[1], out var value) ? value / 1048576 : null;
    }
}