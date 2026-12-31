# Samsung TV integration

The Hub connects directly to the Samsung TV on the local network. No Windows PC, additional daemon, SmartThings account or additional package is needed.

1. Turn the TV on. Find its IPv4 address in its network settings (a DHCP reservation is optional but recommended).
2. Set `Devices:SamsungTv:Host` in ~/.config/cmcore-hub/devices.json to that IPv4 address. The MAC address, broadcast and certificate fingerprint are taken from the existing trusted Windows CMCore configuration. Never bypass the certificate check.
3. Build and deploy the Hub. Open Samsung TV and select Pair TV. Approve the CMCore Hub prompt on the television. The Hub saves its own token at `~/.config/cmcore-hub/tv-token.txt` on the Pi, outside the published directory; never commit or share it.
4. Test volume, mute, navigation, power and Wake-on-LAN. The TV must support wake from standby and have network wake enabled.
5. If authorization expires, use Pair again under TV → Controls. If the certificate changes, verify the replacement fingerprint locally before changing configuration.

The Hub uses the same remote-control protocol as the Windows CMCore app: secure WebSocket on 8002 (pinned TLS certificate), SOAP RenderingControl on 9197 and UDP Wake-on-LAN. Port reachability does not prove the panel/display is on. The Power button sends the TV's power-toggle key, and Wake sends five magic packets. Volume increases above 5 require confirmation; reductions do not. No token is transmitted to the browser. Input selection is via the TV's Source menu.


## Automatic IP recovery

The Hub now checks the saved TV address using its pinned certificate. On Linux, for a directly attached IPv4 subnet it also checks the configured MAC address against the kernel's neighbor cache. If the saved address fails, the Hub looks for the configured MAC in the cache, then performs short TCP probes on the configured local subnet at most once per 30 seconds (wake resets the cooldown). Discovery only scans an active Ethernet/Wi-Fi IPv4 subnet matching the configured broadcast address, with at most 254 usable addresses. No root permissions or extra packages are required.

A newly discovered address must match both the MAC and pinned TLS certificate before it is used. The Hub saves it to `devices.json` atomically when the configuration has not been manually changed; if saving fails, the discovered address is still used for the running session. The existing token remains unchanged by discovery. No remote command is automatically replayed.

### Verify on the Pi

1. Back up `~/.config/cmcore-hub/devices.json`. With the TV on, confirm its real IPv4 and MAC address via the neighbor table or a network scan.
2. Set only the configured TV host to an unused IPv4 address in the same subnet, and restart the Hub.
3. Within a refresh cycle, check `journalctl -u cmcore-hub -n 50 --no-pager` for the rediscovery log and verify the host has been restored to the real address. Check that the certificate and MAC are unchanged.
4. Test volume read/change, navigation, power and wake. Restart the Hub and confirm the saved address works without re-pairing.
5. Shut the TV down and verify the Hub remains responsive and does not replace the host with another device. Wake it again and confirm recovery. Restore the backup if necessary.
