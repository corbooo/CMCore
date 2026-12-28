using Microsoft.AspNetCore.Components;
using CMCore.Hub.Devices.Windows;
using CMCore.Hub.Devices.OpenBench;
using CMCore.Hub.Devices.LocalHub;
using CMCore.Hub.Devices.SamsungTv;

namespace CMCore.Hub.Components.Pages;

public partial class Home : IAsyncDisposable
{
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
        _ => "overview"
    };

    private static readonly (string Id, string Label, string Url, string Icon)[] Navigation =
    [
        ("overview", "Overview", "/", "home"),
        ("system", "Hub", "/?view=system", "hub"),
        ("settings", "Settings", "/?view=settings", "settings")
    ];

    private HostStatus status = default!;
    private readonly CancellationTokenSource cancellation = new();
    private Task? refreshTask;

    private bool displayBusy, displayAsleep, sleepPending;
    private string? displayError;

    protected override void OnInitialized()
    {
        status = HostService.GetStatus();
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
                    status = HostService.GetStatus();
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