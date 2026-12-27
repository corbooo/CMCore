using System.Net.Sockets;

namespace CMCore.Hub.Services;

public enum DeviceAvailability
{
    Checking,
    Reachable,
    Unreachable,
    NotConfigured
}

public sealed class WindowsStatusService(IConfiguration configuration) : BackgroundService
{
    private readonly string? host = configuration["Devices:Windows:Host"];
    private volatile DeviceAvailability availability = DeviceAvailability.Checking;
    public DeviceAvailability Availability => availability;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            availability = DeviceAvailability.NotConfigured;
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                availability = await ProbeAsync(host, stoppingToken) ? DeviceAvailability.Reachable : DeviceAvailability.Unreachable;
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private static async Task<bool> ProbeAsync(string host, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        using var client = new TcpClient();

        try
        {
            await client.ConnectAsync(host, 22, timeout.Token);
            return true;
        }
        catch (SocketException) { return false; }
        catch(OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { return false; }
    }
}