namespace CMCore.Hub.Models;

public sealed record WindowsMetrics(
    string Hostname,
    double? CpuUsage,
    double AvailableMemory,
    double TotalMemory,
    double FreeStorage,
    long UptimeSeconds
);