using CMCore.Hub.Components;
using CMCore.Hub.Devices.Common;
using CMCore.Hub.Devices.Windows;
using CMCore.Hub.Devices.OpenBench;
using CMCore.Hub.Devices.LocalHub;
using CMCore.Hub.Devices.SamsungTv;
using CMCore.Hub.Infrastructure.Networking;
using CMCore.Hub.Infrastructure.Preferences;

var builder = WebApplication.CreateBuilder(args);

var localSettings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".config", "cmcore-hub", "devices.json");
builder.Configuration.AddJsonFile(localSettings, optional: true, reloadOnChange: false);
if (!File.Exists(localSettings) && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("Install ~/.config/cmcore-hub/devices.json before deployment.");

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddSingleton<RefreshPreferences>();
builder.Services.AddSingleton<DeviceGroupPowerService>();
builder.Services.AddSingleton<HostStatusService>();
builder.Services.AddSingleton<DisplayService>();
builder.Services.AddSingleton<SshCommandService>();
builder.Services.AddSingleton<WakeOnLanService>();
builder.Services.AddSingleton<WindowsPowerService>();
builder.Services.AddSingleton<SamsungTvOptions>();
builder.Services.AddSingleton<TvHostResolver>();
builder.Services.AddSingleton<TvRemoteClient>();
builder.Services.AddSingleton<TvVolumeClient>();
builder.Services.AddSingleton<SamsungTvService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<SamsungTvService>());
builder.Services.AddSingleton<OpenBenchConnection>();
builder.Services.AddSingleton<OpenBenchMediaService>();
builder.Services.AddSingleton<OpenBenchService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<OpenBenchService>());

builder.Services.AddSingleton<WindowsStatusService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<WindowsStatusService>());

var app = builder.Build();

var display = app.Services.GetRequiredService<DisplayService>();

if (display.IsSleeping && !await display.WakeAsync()) app.Logger.LogWarning("Could not restore display brightness.");

app.UseAntiforgery();

app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();