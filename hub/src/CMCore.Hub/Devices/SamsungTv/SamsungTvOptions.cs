namespace CMCore.Hub.Devices.SamsungTv;

public sealed class SamsungTvOptions(IConfiguration configuration)
{
    public string Host { get; } = configuration["Devices:SamsungTv:Host"]?.Trim() ?? "";
    public string MacAddress { get; } = configuration["Devices:SamsungTv:MacAddress"]?.Trim() ?? "";
    public string BroadcastAddress { get; } = configuration["Devices:SamsungTv:BroadcastAddress"]?.Trim() ?? "";
    public string CertificateSha256 { get; } = configuration["Devices:SamsungTv:CertificateSha256"]?.Trim() ?? "";
    public int SafeVolumeLimit { get; } = 5;
    public bool IsConfigured => Uri.CheckHostName(Host) != UriHostNameType.Unknown;
}
