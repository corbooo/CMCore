using System.ComponentModel;
using System.Diagnostics;

namespace CMCore.Hub.Infrastructure.Networking;

public sealed class SshCommandService(ILogger<SshCommandService> logger)
{
    public async Task<string?> RunAsync(string host, string user, string identityFile, string command, CancellationToken cancellationToken)
    {
        if (!File.Exists(identityFile)) return null;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ssh",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true 
            }
        };

        string[] arguments =
        [
            "-T",
            "-i", identityFile,
            "-o", "IdentitiesOnly=yes",
            "-o", "BatchMode=yes",
            "-o", "StrictHostKeyChecking=yes",
            "-o", "ConnectTimeout=5",
            "-l", user,
            host,
            command
        ]; 

        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);

        var started = false;

        try
        {
            started = process.Start();

            if (!started) return null;

            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);

            await Task.WhenAll(output, error, process.WaitForExitAsync(timeout.Token));

            if (process.ExitCode != 0)
            {
                logger.LogDebug("SSH command failed with exit code {Code}.", process.ExitCode);
                return null;
            }

            return await output;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
        catch (Exception ex) when (ex is IOException or Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "SSH command failed.");
            return null;
        }
        finally
        {
            try
            {
                if (started && !process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { logger.LogDebug(ex, "SSH process cleanup failed."); }
        }
    }
}