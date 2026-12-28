using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace CMCore.Hub.Devices.LocalHub;

public sealed class DisplayService(ILogger<DisplayService> logger)
{
    private readonly string? backlight = FindBacklight();
    private readonly SemaphoreSlim gate = new(1, 1);

    private int? previousBrightness;
    private static readonly string LevelFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "cmcore-hub", "screen-level");

    public bool IsSupported => backlight is not null && File.Exists("/usr/bin/brightnessctl");

    public bool IsSleeping => GetBrightness() == 0;

    public int? BrightnessPercent
    {
        get
        {
            var current = GetBrightness();
            var maximum = GetBrightness("max_brightness");

            if (current is null || maximum is null or <= 0) return null;

            return (int)Math.Round(current.Value * 100.0 / maximum.Value);
        }
    }

    public async Task<bool> SetBrightnessPercentAsync(int percent)
    {
        if (!IsSupported || percent is < 5 or > 100) return false;

        await gate.WaitAsync();

        try
        {
            if (GetBrightness() is not > 0) return false;

            return await SetBrightnessAsync($"{percent}%");
        }
        finally { gate.Release(); }
    }

    public Task<bool> SleepAsync() => ChangeAsync(sleep: true);

    public Task<bool> WakeAsync() => ChangeAsync(sleep: false);

    private async Task<bool> ChangeAsync(bool sleep)
    {
        if (!IsSupported)  return false;

        await gate.WaitAsync();

        try
        {
            var current = GetBrightness();

            if (current is null) return false;

            if (sleep)
            {
                if (current == 0) return true;

                previousBrightness = current;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LevelFile)!);
                    File.WriteAllText(LevelFile, current.Value.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Could not save display brightness.");
                }

                return await SetBrightnessAsync("0") && IsSleeping;
            }

            if (current > 0) return true;

            try
            {
                if (File.Exists(LevelFile) && int.TryParse(File.ReadAllText(LevelFile), out var level) &&
                    level > 0 && GetBrightness("max_brightness") is int max && level <= max)
                    previousBrightness = level;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not restore saved brightness.");
            }
            var value = previousBrightness?.ToString(CultureInfo.InvariantCulture) ?? "75%";

            return await SetBrightnessAsync(value) && GetBrightness() is > 0;
        }
        finally { gate.Release(); }
    }

    private int? GetBrightness(string file = "brightness")
    {
        if (backlight is null) return null;

        try { return int.TryParse(File.ReadAllText(Path.Combine(backlight, file)), out var value) ? value : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Unable to read display brightness.");
            return null;
        }
    }

    private async Task<bool> SetBrightnessAsync(string value)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "/usr/bin/brightnessctl",
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList =
                {
                    "--quiet",
                    "--device",
                    Path.GetFileName(backlight!),
                    "set",
                    value
                }
            }
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

        try
        {
            if (!process.Start()) return false;

            await process.WaitForExitAsync(timeout.Token);

            return process.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { logger.LogWarning(ex, "Display command cleanup failed."); }

            logger.LogWarning("Display command timed out.");
            return false;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            logger.LogError(ex, "Display command failed.");
            return false;
        }
    }

    private static string? FindBacklight()
    {
        const string path = "/sys/class/backlight";

        if (!OperatingSystem.IsLinux() || !Directory.Exists(path)) return null;

        var devices = Directory.GetDirectories(path);

        return devices.Length == 1 ? devices[0] : null;
    }
}