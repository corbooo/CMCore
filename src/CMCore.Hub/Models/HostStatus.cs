namespace CMCore.Hub.Models;

public sealed record HostStatus(
    string Hostname,
    string Architecture,
    double? Temperature,
    double? AvailableMemory,
    double? FreeStorage,
    TimeSpan Uptime
);