using System.Globalization;
using CMCore.Hub.Models;

namespace CMCore.Hub.Services;

internal sealed class OpenBenchProbe
{
    // No agent or root privileges: built-in Linux files and the optional NVIDIA driver utility.
    public const string Command = """
        export LC_ALL=C
        awk '/^cpu / { total=0; for(i=2;i<=9;i++) total+=$i; printf "cpu %.0f %.0f\n",total,$5+$6; exit }' /proc/stat
        awk '/^MemTotal:/ {t=$2} /^MemAvailable:/ {a=$2} END {if(t>0 && a!="") print "mem",t,a}' /proc/meminfo
        df -Pk / 2>/dev/null | awk 'NR==2 {print "disk",$2,$4}'
        awk '{print "uptime",$1}' /proc/uptime
        for sensor in /sys/class/hwmon/hwmon*; do
            case "$(cat "$sensor/name" 2>/dev/null)" in
                coretemp|k10temp|zenpower)
                    for label in "$sensor"/temp*_label; do
                        case "$(cat "$label" 2>/dev/null)" in
                            "Package id 0"|Tdie|Tctl)
                                if [ -r "${label%_label}_input" ]; then
                                    printf 'cpu_temp '; cat "${label%_label}_input"
                                    break 2
                                fi ;;
                        esac
                    done
                    if [ -r "$sensor/temp1_input" ]; then
                        printf 'cpu_temp '; cat "$sensor/temp1_input"
                        break
                    fi ;;
            esac
        done
        if command -v nvidia-smi >/dev/null 2>&1; then
            gpu=$(timeout 4s nvidia-smi --query-gpu=name,utilization.gpu,temperature.gpu,memory.used,memory.total --format=csv,noheader,nounits 2>/dev/null | head -n 1)
            if [ -n "$gpu" ]; then printf 'gpu %s\n' "$gpu"; fi
        fi
        true
        """;

    private (double Total, double Idle)? previousCpu;

    public void Reset() => previousCpu = null;

    public OpenBenchMetrics Parse(string output)
    {
        double? cpu = null, cpuTemperature = null, totalMemory = null, availableMemory = null;
        double? totalStorage = null, freeStorage = null, uptime = null;
        OpenBenchGpuMetrics? gpu = null;
        (double Total, double Idle)? sample = null;

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var index = line.IndexOf(' ');
            if (index < 0) continue;
            var key = line[..index];
            var value = line[(index + 1)..];
            var fields = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            switch (key)
            {
                case "cpu" when fields.Length == 2:
                    if (Number(fields[0]) is double total && Number(fields[1]) is double idle &&
                        total > 0 && idle >= 0 && idle <= total)
                    {
                        sample = (total, idle);
                        if (previousCpu is { } last && total > last.Total && idle >= last.Idle) cpu = Math.Clamp(100 * (1 - (idle - last.Idle) / (total - last.Total)), 0, 100);
                    }
                    break;
                case "cpu_temp":
                    if (Number(value) is double temp && temp is > -40000 and < 150000) cpuTemperature = temp / 1000;
                    break;
                case "mem" when fields.Length == 2:
                    totalMemory = GiBFromKiB(fields[0]);
                    availableMemory = GiBFromKiB(fields[1]);
                    break;
                case "disk" when fields.Length == 2:
                    totalStorage = GiBFromKiB(fields[0]);
                    freeStorage = GiBFromKiB(fields[1]);
                    break;
                case "uptime":
                    if (Number(value) is double seconds && seconds is >= 0 and < 1e10) uptime = seconds;
                    break;
                case "gpu":
                    var parts = value.Split(',', StringSplitOptions.TrimEntries);
                    if (parts.Length >= 5)
                    {
                        var name = string.Join(", ", parts[..^4]);
                        gpu = new(name, Percent(parts[^4]), Number(parts[^3]), NonNegative(parts[^2]) / 1024, NonNegative(parts[^1]) / 1024);
                    }
                    break;
            }
        }

        previousCpu = sample;
        return new(cpu, cpuTemperature, totalMemory, availableMemory, totalStorage, freeStorage, uptime, gpu);
    }

    private static double? Number(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;

    private static double? NonNegative(string value) => Number(value) is double n && n >= 0 ? n : null;
    private static double? Percent(string value) => Number(value) is double n && n is >= 0 and <= 100 ? n : null;
    private static double? GiBFromKiB(string value) => NonNegative(value) / 1048576;
}
