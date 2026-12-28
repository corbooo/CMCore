using Microsoft.AspNetCore.Components;
using CMCore.Hub.Infrastructure.Preferences;
using CMCore.Hub.Devices.Common;
using CMCore.Hub.Devices.Windows;
using CMCore.Hub.Devices.OpenBench;
using CMCore.Hub.Devices.LocalHub;
using CMCore.Hub.Devices.SamsungTv;

namespace CMCore.Hub.Components.Pages;

public partial class Home : IAsyncDisposable
{
    [Inject] private DeviceGroupPowerService GroupPower { get; set; } = default!;
    [Inject] private RefreshPreferences Preferences { get; set; } = default!;
    [Inject] private HostStatusService HostService { get; set; } = default!;
    [Inject] private DisplayService Display { get; set; } = default!;
    [Inject] private WindowsStatusService WindowsStatus { get; set; } = default!;
    [Inject] private OpenBenchService OpenBench { get; set; } = default!;
    [Inject] private SamsungTvService SamsungTv { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "view")]
    public string? View { get; set; }

    private string CurrentView => View switch
    {
        "system" => "system",
        "settings" => "settings",
        "windows" => "windows",
        "openbench" => "openbench",
        "openbench-details" => "openbench-details",
        "openbench-media" => "openbench-media",
        "tv" => "tv",
        "tv-details" => "tv-details",
        _ => "home"
    };

    private string CurrentSection => CurrentView switch
    {
        "openbench-details" or "openbench-media" => "openbench",
        "tv-details" => "tv",
        _ => CurrentView
    };

    private string CurrentTheme => CurrentSection switch
    {
        "windows" => "windows",
        "openbench" => "linux",
        "tv" => "tv",
        _ => "pi"
    };

    private string PageHeading => CurrentSection switch
    {
        "windows" => "Windows PC",
        "openbench" => "OpenBench",
        "tv" => "Samsung TV",
        "system" => "Hub system",
        "settings" => "Settings",
        _ => "Home"
    };

    private static readonly (string Id, string Label, string Url, string Icon, string Theme)[] Navigation =
    [
        ("home", "Home", "/", "home", "pi"),
        ("windows", "Windows", "/?view=windows", "windows", "windows"),
        ("openbench", "Bench", "/?view=openbench", "linux", "linux"),
        ("tv", "TV", "/?view=tv", "tv", "tv"),
        ("system", "Hub", "/?view=system", "hub", "pi"),
        ("settings", "Settings", "/?view=settings", "settings", "pi")
    ];

    private static readonly (string Id, string Label, string Url, string Icon)[] OpenBenchTabs =
    [
        ("openbench", "Controls", "/?view=openbench", "power"),
        ("openbench-details", "Hardware", "/?view=openbench-details", "hardware"),
        ("openbench-media", "Media", "/?view=openbench-media", "media")
    ];

    private static readonly (string Id, string Label, string Url, string Icon)[] TvTabs =
    [
        ("tv", "Controls", "/?view=tv", "volume"),
        ("tv-details", "Remote", "/?view=tv-details", "remote")
    ];

    private HostStatus status = default!;
    private long hostSampleAt;
    private readonly CancellationTokenSource cancellation = new();
    private Task? refreshTask;

    private bool displayBusy, displayAsleep, sleepPending;
    private string? displayError;
    private bool groupBusy, confirmSleep;
    private string? groupMessage;

    protected override void OnParametersSet() { if (CurrentView != "home") confirmSleep = false; }

    private async Task RunGroupAsync(bool start)
    {
        if (groupBusy) return;
        confirmSleep = false;
        groupBusy = true;
        groupMessage = null;
        try { groupMessage = await GroupPower.ExecuteAsync(start); }
        finally { groupBusy = false; }
    }

    protected override void OnInitialized()
    {
        status = HostService.GetStatus();
        hostSampleAt = Environment.TickCount64;
        displayAsleep = Display.IsSleeping;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender) refreshTask = RefreshAsync();
        if (!sleepPending) return;

        sleepPending = false;

        try
        {
            if (!await Display.SleepAsync())
            {
                displayAsleep = Display.IsSleeping;
                displayError = "Unable to put the display to sleep.";
            }
        }
        finally
        {
            displayBusy = false;
            StateHasChanged();
        }
    }

    private void SleepDisplay()
    {
        if (displayBusy || !Display.IsSupported) return;

        displayBusy = true;
        displayError = null;
        displayAsleep = true;
        sleepPending = true;
    }

    private async Task WakeDisplayAsync()
    {
        if (displayBusy) return;

        displayBusy = true;

        try
        {
            if (await Display.WakeAsync())
            {
                displayAsleep = false;
                displayError = null;
            }
            else { displayError = "Unable to restore display brightness."; }
        }
        finally { displayBusy = false; }
    }

    private async Task ChangeBrightnessAsync(ChangeEventArgs args)
    {
        if (displayBusy || !int.TryParse(args.Value?.ToString(), out var percent)) return;

        displayBusy = true;
        displayError = null;

        try { if (!await Display.SetBrightnessPercentAsync(percent)) displayError = "Unable to adjust display brightness."; }
        finally { displayBusy = false; }
    }

    private async Task RefreshAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));

        try
        {
            while (await timer.WaitForNextTickAsync(cancellation.Token))
            {
                await InvokeAsync(() =>
                {
                    var seconds = Preferences.Seconds(RefreshTarget.Hub);
                    if (seconds > 0 && Environment.TickCount64 - hostSampleAt >= seconds * 1000L)
                    {
                        status = HostService.GetStatus();
                        hostSampleAt = Environment.TickCount64;
                    }
                    StateHasChanged();
                });
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        cancellation.Cancel();

        if (refreshTask is not null) await refreshTask;

        cancellation.Dispose();
    }
}