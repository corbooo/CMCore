namespace CMCore.Hub.Devices.LocalHub;

public sealed record HostStatus(
    string Hostname,
    string Architecture,
    double? Temperature,
    double? AvailableMemory,
    double? FreeStorage,
    TimeSpan Uptime
);