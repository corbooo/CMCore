namespace CMCore.Hub.Devices.OpenBench;

public sealed record OpenBenchMetrics(
    double? CpuUsage,
    double? CpuTemperature,
    double? TotalMemory,
    double? AvailableMemory,
    double? TotalStorage,
    double? FreeStorage,
    double? UptimeSeconds,
    OpenBenchGpuMetrics? Gpu)
{
    public double? MemoryUsage => Usage(TotalMemory, AvailableMemory);
    public double? StorageUsage => Usage(TotalStorage, FreeStorage);

    private static double? Usage(double? total, double? available) => total is > 0 && available is >= 0 ? Math.Clamp(100 * (1 - available.Value / total.Value), 0, 100) : null;
}

public sealed record OpenBenchGpuMetrics(
    string Name,
    double? Usage,
    double? Temperature,
    double? UsedMemory,
    double? TotalMemory);
