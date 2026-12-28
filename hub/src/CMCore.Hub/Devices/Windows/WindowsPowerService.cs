using CMCore.Hub.Infrastructure.Networking;

namespace CMCore.Hub.Devices.Windows;

public enum WindowsPowerAction
{
    Wake,
    Sleep,
    Restart,
    Shutdown
}

public sealed class WindowsPowerService(IConfiguration configuration, SshCommandService ssh, WakeOnLanService wakeOnLan, WindowsStatusService status)
{
    private readonly string? host = configuration["Devices:Windows:Host"];
    private readonly string user = configuration["Devices:Windows:User"] ?? "cmcore";

    private readonly string identityFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "cmcore_windows");

    public async Task<bool> ExecuteAsync(WindowsPowerAction action)
    {
        try
        {
            if (action == WindowsPowerAction.Wake) return await wakeOnLan.WakeAsync("Windows");
            if (string.IsNullOrWhiteSpace(host)) return false;

            var command = action switch
            {
                WindowsPowerAction.Sleep => @"C:\ProgramData\CMCore\WindowsProbe\CMCore.WindowsProbe.exe --sleep",
                WindowsPowerAction.Restart => "shutdown.exe /r /t 0",
                WindowsPowerAction.Shutdown => "shutdown.exe /s /t 0",
                _ => throw new ArgumentOutOfRangeException(nameof(action))
            };

            return await ssh.RunAsync(host, user, identityFile, command, CancellationToken.None) is not null;
        }
        finally { status.RequestRefresh(); }
    }
}