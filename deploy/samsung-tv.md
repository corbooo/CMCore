# Samsung TV integration

The Hub connects directly to the Samsung TV on the local network. No Windows PC, additional daemon, SmartThings account or additional package is needed.

1. Turn the TV on. Find its IPv4 address in its network settings and reserve that address in the router's DHCP settings.
2. Set `Devices:SamsungTv:Host` in the Hub's appsettings.json to that IPv4 address. The MAC address, broadcast and certificate fingerprint are taken from the existing trusted Windows CMCore configuration. Never bypass the certificate check.
3. Build and deploy the Hub. Open Samsung TV and select Pair TV. Approve the CMCore Hub prompt on the television. The Hub saves its own token at `~/.config/cmcore-hub/tv-token.txt` on the Pi, outside the published directory; never commit or share it.
4. Test volume, mute, navigation, power and Wake-on-LAN. The TV must support wake from standby and have network wake enabled.
5. If authorization expires, use Pair again on the remote details page. If the certificate changes, verify the replacement fingerprint locally before changing configuration.

The Hub uses the same remote-control protocol as the Windows CMCore app: secure WebSocket on 8002 (pinned TLS certificate), SOAP RenderingControl on 9197 and UDP Wake-on-LAN. Port reachability does not prove the panel/display is on. The Power button sends the TV's power-toggle key, and Wake sends five magic packets. Volume increases above 5 require confirmation; reductions do not. No token is transmitted to the browser. Input selection is via the TV's Source menu.
