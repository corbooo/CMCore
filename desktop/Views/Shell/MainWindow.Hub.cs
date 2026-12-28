using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow
{
    private readonly SshService _hub = new("cmcore-pi");

    private static string PiSsh => Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe");

    private void PiTerminal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(PiSsh, "cm-pi") { UseShellExecute = true });
        }
        catch (Exception) { CoreDialog.Notice(this, "SSH", "Check Windows OpenSSH and the cm-pi alias."); }
    }

    private async void PiDesktop_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.IsEnabled = false;
        try
        {
            var viewer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                      "TigerVNC", "vncviewer.exe");
            if (!File.Exists(viewer))
            {
                var picker = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Select TigerVNC Viewer", Filter = "TigerVNC Viewer|vncviewer*.exe"
                };
                if (picker.ShowDialog(this) != true) return;
                viewer = picker.FileName;
            }

            // Read the same destination as the personal terminal without opening an SSH session.
            using var config = Process.Start(new ProcessStartInfo(PiSsh, "-G cm-pi")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            }) ?? throw new InvalidOperationException();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var settings = await config.StandardOutput.ReadToEndAsync(timeout.Token);
            await config.WaitForExitAsync(timeout.Token);
            var host = settings.Split('\n').FirstOrDefault(line => line.StartsWith("hostname ", StringComparison.OrdinalIgnoreCase))?[9..].Trim();
            if (config.ExitCode != 0 || string.IsNullOrEmpty(host) || host.StartsWith('-') ||
                Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4))
                throw new InvalidOperationException();

            Process.Start(new ProcessStartInfo(viewer) { UseShellExecute = false, ArgumentList = { host } });
        }
        catch (Exception) { CoreDialog.Notice(this, "Mirror Desktop", "Check TigerVNC Viewer and the cm-pi alias in SSH config."); }
        finally { button.IsEnabled = true; }
    }

    private async void Hub_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true || HubHost.Visibility == Visibility.Visible) return;
        ShowScreen(HubHost, HubNav);
        await ReadHubAsync("status");
    }

    private async void HubCommand_Click(object sender, RoutedEventArgs e) { if (sender is Button { Tag: string action } && action is "wake" or "sleep" or "status") await ReadHubAsync(action); }

    private async Task ReadHubAsync(string action)
    {
        if (!HubControls.IsEnabled) return;
        HubControls.IsEnabled = false;
        HubResult.Text = "Checking Hub…";

        try { HubResult.Text = await _hub.ExecuteAsync(action, cancellationToken: _appLifetime.Token);  }
        catch (OperationCanceledException) when (_appLifetime.IsCancellationRequested) { }
        catch (Exception){ HubResult.Text = "Hub unavailable. Check home Wi-Fi and run ssh cmcore-pi status."; }
        finally { HubControls.IsEnabled = true; }
    }
}
