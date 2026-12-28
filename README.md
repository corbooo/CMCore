# CMCore Hub

A .NET 10 Blazor touchscreen for an always-on Raspberry Pi. Chromium opens the app at `http://127.0.0.1:5080`. Keep it on loopback. Device control works over the local network without a cloud account.

## Daily use

- **Start all** wakes Windows, OpenBench and the TV. Wait for the machines to boot, then use **Mirror Desktop** in CMCore for Windows.
- **Sleep All** asks for confirmation, sleeps Windows, powers off OpenBench and sends one power toggle to a paired, reachable TV. Save Ubuntu work first. The Pi stays on. Check the TV before tapping again, especially from another controller. A reachable TV in standby could turn on.
- **Media** opens the active OpenBench player. It needs a logged-in desktop session. A cold boot can still require login. Test a full boot and mirror before relying on keyboard-free mornings.
- The top-right power icon sleeps the touchscreen. Tap the screen to wake. Refresh works even when automatic checks are set to Never. Power commands temporarily increase polling.

## Upgrade an existing Pi

Use PowerShell from the repository root. The existing aliases are `cm-pi` for administration and `openbench` for the Ubuntu desktop. Run the migration **before** replacing the old deployment. It reads the working device settings on the Pi and leaves an existing private file alone.

```powershell
ssh cm-pi 'mkdir -p ~/.cache/cmcore-setup'
scp deploy/prepare-pi.sh deploy/authorize-client.sh deploy/cmcore-pi.py cm-pi:.cache/cmcore-setup/
ssh cm-pi 'cd ~/.cache/cmcore-setup && sed -i "s/\r$//" *.sh *.py && bash prepare-pi.sh'
```

Configure the OpenBench desktop username under Devices.OpenBench.User in the local device configuration. Keep the existing service, kiosk, TV token, SSH keys and power permissions.

```powershell
dotnet build -c Release
.\deploy.ps1
ssh cm-pi 'systemctl is-active cmcore-hub && curl -fsS http://127.0.0.1:5080/ -o /dev/null'
```

Run each step only after the previous one succeeds. The release script stages a self-contained ARM64 build, checks service health and keeps the previous installation for rollback. On failure, inspect `ssh cm-pi 'journalctl -u cmcore-hub -n 60 --no-pager'`. A healthy web page alone does not verify device credentials.

## New installation

1. Use a 64-bit Pi desktop with Chromium, Python 3, brightnessctl, curl and OpenSSH. Confirm the desktop login can read the backlight and use brightnessctl without sudo. Configure verified SSH aliases in Windows.
2. Copy `deploy/devices.example.json` to `~/.config/cmcore-hub/devices.json` on the Pi, owned by the service user with mode 600. Enter real hosts, Ethernet MACs, broadcast addresses, Ubuntu desktop user and trusted TV certificate pin there. Keep this file outside the checkout. Copy the three setup files as above and run prepare-pi.sh to install the helper.
3. Use separate Pi keys `~/.ssh/cmcore_windows` and `~/.ssh/cmcore_openbench`. Authorize only their public keys for the automation accounts. Verify host identities before adding them to known_hosts. See [OpenBench](deploy/openbench.md), [media](deploy/openbench-media.md) and [TV pairing](deploy/samsung-tv.md). Replace sample user and host names in the templates. For Windows, publish `dotnet publish src/CMCore.WindowsProbe -c Release -r win-x64 --self-contained true` and install its publish folder at `C:\ProgramData\CMCore\WindowsProbe`. The Windows SSH account needs permission to run the probe and the power actions you enable.
4. The deployment script requires an existing healthy service. For the first installation run `dotnet publish src/CMCore.Hub -c Release -r linux-arm64 --self-contained true -o src/CMCore.Hub/bin/hub-linux-arm64`. Create `~/cmcore-hub` on the Pi and copy the entire hub-linux-arm64 directory into it. Make CMCore.Hub executable. Replace PI_USER in a local copy of deploy/cmcore-hub.service, check the home path, install it under /etc/systemd/system and run `sudo systemctl daemon-reload` then `sudo systemctl enable --now cmcore-hub`. Start deploy/cmcore-kiosk.sh from the graphical session. Use LF endings on Linux.
5. Test local controls first. [Connect Windows and Android](deploy/pi-clients.md) separately if desired.

## Personal access

The Windows terminal uses the personal pi alias. Android's optional Pi console uses its own key under the same login. Only the two display keys use the forced display helper. Keep the console keys separate from those helper entries.

OpenBench media controls run directly under the configured desktop account without additional sudo permissions. Restart the Hub after editing the private device configuration.

## Where to make changes

| Change | Start here |
| --- | --- |
| Home cards or shortcuts | Components/Views/HomeDashboardView.razor and DeviceTile.razor |
| Navigation or refresh routing | Components/Pages/Home.razor and Home.razor.cs |
| Colors, buttons, 800×480 layout | wwwroot/app.css and hub.css |
| Startup or end-of-day behavior | Devices/Common/DeviceGroupPowerService.cs |
| Poll intervals | Infrastructure/Preferences/RefreshPreferences.cs and SettingsView.razor |
| Device integration | Devices/<device>, then register in Program.cs |
| Remote Pi commands | deploy/cmcore-pi.py and the two client views |

Paths are relative to src/CMCore.Hub except deploy. For a new device, start with a read-only status call, add its own view, then a Home shortcut. Keep credentials outside source and group power membership explicit. Exercise offline, long-running, cancelled and unavailable states before enabling a new command.

For UI work, run `dotnet run --project src/CMCore.Hub` and open localhost:5080. With no local device file, Development allows an unconfigured preview. A configured instance sends real commands. Check each tab at 800×480, test Never plus manual refresh, then test display wake, media and TV volume. Save work and check each device individually before testing group commands.

Never publish existing history without review. Local settings, SSH keys, TV tokens, the patch bundle and configured builds stay private.
