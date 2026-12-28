namespace CMCore.Hub.Devices.Windows;

public sealed record WindowsMetrics(
    string Hostname,
    double? CpuUsage,
    double AvailableMemory,
    double TotalMemory,
    double FreeStorage,
    long UptimeSeconds
);