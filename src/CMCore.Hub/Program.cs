using CMCore.Hub.Components;
using CMCore.Hub.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddSingleton<HostStatusService>();
builder.Services.AddSingleton<DisplayService>();
builder.Services.AddSingleton<SshCommandService>();
builder.Services.AddSingleton<WakeOnLanService>();
builder.Services.AddSingleton<WindowsPowerService>();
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