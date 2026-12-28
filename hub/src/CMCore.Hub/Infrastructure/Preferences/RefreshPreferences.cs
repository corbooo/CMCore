using System.Text.Json;

namespace CMCore.Hub.Infrastructure.Preferences;

public enum RefreshTarget { Windows, OpenBench, Tv, Hub, Media }

public sealed class RefreshPreferences
{
    public static IReadOnlyList<int> Intervals { get; } = Array.AsReadOnly(new[] { 5, 10, 15, 30, 60, 120, 0 });

    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "cmcore-hub", "refresh.json");
    private readonly ILogger<RefreshPreferences> logger;
    private readonly object gate = new();
    private readonly Dictionary<RefreshTarget, SemaphoreSlim> signals = new()
    {
        [RefreshTarget.Windows] = new(0, 1),
        [RefreshTarget.OpenBench] = new(0, 1),
        [RefreshTarget.Tv] = new(0, 1)
    };
    private Dictionary<RefreshTarget, int> values = new();
    private readonly Dictionary<RefreshTarget, TaskCompletionSource<bool>> pending = new();

    public RefreshPreferences(ILogger<RefreshPreferences> logger)
    {
        this.logger = logger;
        try { if (File.Exists(path)) values = JsonSerializer.Deserialize<Dictionary<RefreshTarget, int>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { logger.LogWarning(ex, "Unable to load refresh preferences. Using defaults."); }
    }

    public int Seconds(RefreshTarget target) { lock (gate) return values.TryGetValue(target, out var seconds) && Intervals.Contains(seconds) ? seconds : target == RefreshTarget.Media ? 10 : 30; }

    public bool TrySet(RefreshTarget target, int seconds)
    {
        if (!Enum.IsDefined(target) || !Intervals.Contains(seconds)) return false;
        lock (gate)
        {
            var updated = new Dictionary<RefreshTarget, int>(values) { [target] = seconds };
            var temporary = path + ".next";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(temporary, JsonSerializer.Serialize(updated));
                File.Move(temporary, path, overwrite: true);
                values = updated;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Unable to save refresh preferences.");
                return false;
            }
        }
        RequestRefresh(target);
        return true;
    }

    // Each hosted device has its own coalesced signal. A setting change or command
    // can interrupt an idle wait without starting an overlapping network request.
    public void RequestRefresh(RefreshTarget target)
    {
        if (!signals.TryGetValue(target, out var signal)) return;
        lock (signal) { if (signal.CurrentCount == 0) signal.Release(); }
    }

    // Manual refreshes use the same coalesced background probe and can await its result.
    public async Task<bool> RequestRefreshAsync(RefreshTarget target, CancellationToken cancellationToken)
    {
        if (!signals.ContainsKey(target)) return false;
        Task<bool> completion;
        lock (gate)
        {
            if (!pending.TryGetValue(target, out var request))
                pending[target] = request = new(TaskCreationOptions.RunContinuationsAsynchronously);
            completion = request.Task;
            RequestRefresh(target);
        }

        try { return await completion.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken); }
        catch (TimeoutException) { return false; }
    }

    public void NotifyRefreshed(RefreshTarget target)
    {
        lock (gate)
        {
            if (pending.Remove(target, out var request)) request.TrySetResult(true);
        }
    }

    public Task<bool> WaitAsync(RefreshTarget target, int seconds, CancellationToken cancellationToken) => signals[target].WaitAsync(seconds == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds), cancellationToken);
}
