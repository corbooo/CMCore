using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;

try
{
    if (args is ["--sleep"])
    {
        Native.Sleep();
        return 0;
    }

    if (args.Length != 0)
    {
        Console.Error.WriteLine("Unknown command.");
        return 1;
    }

    var before = Native.ReadCpuTimes();
    await Task.Delay(500);
    var after = Native.ReadCpuTimes();

    var idle = after.Idle - before.Idle;
    var total = after.Kernel - before.Kernel + after.User - before.User;

    double? cpuUsage = total == 0 ? null : Math.Round(Math.Clamp(100.0 * (1.0 - (double)idle / total), 0, 100), 1);

    var memory = Native.ReadMemory();

    var root = Path.GetPathRoot(Environment.SystemDirectory) ?? throw new InvalidOperationException("System drive unavailable.");

    var drive = new DriveInfo(root);

    var status = new
    {
        Hostname = Environment.MachineName,
        CpuUsage = cpuUsage,
        AvailableMemory = Math.Round(memory.AvailablePhysical / 1073741824d, 2),
        TotalMemory = Math.Round(memory.TotalPhysical / 1073741824d, 2),
        FreeStorage = Math.Round(drive.AvailableFreeSpace / 1073741824d, 2),
        UptimeSeconds = Environment.TickCount64 / 1000
    };

    Console.WriteLine(JsonSerializer.Serialize(status));
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

internal static class Native
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern byte SetSuspendState(byte hibernate, byte force, byte diableWakeEvents);

    public static (ulong Idle, ulong Kernel, ulong User) ReadCpuTimes()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) throw new Win32Exception(Marshal.GetLastWin32Error());

        return (idle, kernel, user);
    }

    public static MemoryStatus ReadMemory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };

        if (!GlobalMemoryStatusEx(ref status)) throw new Win32Exception(Marshal.GetLastWin32Error());

        return status;
    }

    public static void Sleep() { if (SetSuspendState(0, 0, 0) == 0) throw new Win32Exception(Marshal.GetLastWin32Error()); }

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}