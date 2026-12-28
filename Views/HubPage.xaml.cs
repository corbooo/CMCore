using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class HubPage : ContentPage
{
    private const string Prefix = "cmcore.pi.";
    private bool busy, configured;
    private string address = "", username = "", pin = "";

    public HubPage()
    {
        InitializeComponent();
        address = Address.Text = Preferences.Default.Get(Prefix + "address", "");
        username = Username.Text = Preferences.Default.Get(Prefix + "user", "");
        pin = Pin.Text = Preferences.Default.Get(Prefix + "pin", "");
        configured = pin.Length > 0;
        Setup.IsVisible = !configured;
        ConsoleButton.IsVisible = configured;
        Controls.IsEnabled = configured;
        Result.Text = "Verify the Pi connection below.";
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (configured) await RunAsync("status");
    }

    private async void CopyConsoleKey_Clicked(object? sender, EventArgs e)
    {
        if (busy) return;
        busy = true;
        try
        {
            if (!await DeviceAuthenticationService.AuthenticateAsync("Raspberry Pi")) return;
            var key = await SshIdentityService.GetPiConsolePublicKeyAsync();
            var hash = System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(key.Split(' ')[1]));
            await Clipboard.Default.SetTextAsync(key);
            Result.Text = $"Console key copied.\nSHA256:{Convert.ToBase64String(hash).TrimEnd('=')}";
        }
        catch (Exception) { Result.Text = "Could not copy the console key."; }
        finally { busy = false; }
    }

    private async void Console_Clicked(object? sender, EventArgs e)
    {
        if (!configured || busy) return;
        busy = true;
        try
        {
            if (await DeviceAuthenticationService.AuthenticateAsync("Raspberry Pi"))
                await Navigation.PushModalAsync(new CommandConsolePage(username, pin, address));
        }
        catch (Exception) { Result.Text = "Could not open the console."; }
        finally { busy = false; }
    }

    private void Settings_Clicked(object? sender, EventArgs e) => Setup.IsVisible = !Setup.IsVisible;
    private async void Save_Clicked(object? sender, EventArgs e) => await RunAsync("status", true);
    private async void Refresh_Clicked(object? sender, EventArgs e) => await RunAsync("status");
    private async void Wake_Clicked(object? sender, EventArgs e) => await RunAsync("wake");
    private async void Sleep_Clicked(object? sender, EventArgs e) => await RunAsync("sleep");

    private async Task RunAsync(string action, bool save = false)
    {
        if (busy) return;
        busy = true;
        Controls.IsEnabled = Setup.IsEnabled = false;
        Result.Text = "Checking Hub…";
        try
        {
            var host = save ? Address.Text?.Trim() ?? "" : address;
            var user = save ? Username.Text?.Trim() ?? "" : username;
            var fingerprint = save ? Pin.Text?.Trim() ?? "" : pin;
            if (!fingerprint.StartsWith("SHA256:", StringComparison.Ordinal) || user.Length == 0 ||
                !DeviceDiscoveryService.IsHomeAddress(host))
            {
                Result.Text = "Check the local address, username and SHA256 fingerprint.";
                return;
            }
            var result = await new SshService(user, fingerprint).ExecuteHubAsync(host, action);
            if (!result.StartsWith("Hub service", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected Hub response.");
            Result.Text = result;
            if (!save) return;
            Preferences.Default.Set(Prefix + "address", address = host);
            Preferences.Default.Set(Prefix + "user", username = user);
            Preferences.Default.Set(Prefix + "pin", pin = fingerprint);
            configured = ConsoleButton.IsVisible = true;
            Setup.IsVisible = false;
        }
        catch (Exception)
        {
            Result.Text = "Check home Wi-Fi, the Pi fingerprint and the restricted SSH key.";
        }
        finally
        {
            busy = false;
            Controls.IsEnabled = configured;
            Setup.IsEnabled = true;
        }
    }
}
