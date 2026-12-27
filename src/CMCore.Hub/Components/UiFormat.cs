namespace CMCore.Hub.Components;

public static class UiFormat
{
    public static string Number(double? value, string unit) => value.HasValue ? $"{value.Value:F1}{unit}" : "N/A";
    public static string Uptime(TimeSpan value) => $"{(int)value.TotalHours}h {value.Minutes}m";
}