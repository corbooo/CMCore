# OpenBench integration

OpenBench uses the installed Ubuntu OpenSSH server and systemd; no separate CMCore agent, runtime or scripts are required on OpenBench.

- Hub: runs on the Pi as corbin. Its SSH private key is ~/.ssh/cmcore_openbench, with the host key verified in ~/.ssh/known_hosts.
- OpenBench: cmcore is a dedicated non-administrator account; its public key is in /home/cmcore/.ssh/authorized_keys.
- /etc/ssh/sshd_config.d/00-hardening.conf must permit both corbin and cmcore (preserve other hardening settings).
- /etc/sudoers.d/cmcore-hub permits only `cmcore ALL=(root) NOPASSWD: /usr/bin/systemctl poweroff`. Validate with visudo.
- Keep personal corbin SSH access and existing sudoers rules separate.
- Host and Wake-on-LAN MAC/broadcast are in appsettings.json under Devices:OpenBench.
- The Hub probes port 22 and checks SSH authentication; it sends a WoL packet or the verified shutdown command. Unreachable does not necessarily mean powered off.
- Restart and desktop-session operations are intentionally not enabled in this first implementation; they require distinct permissions/session design.

## Checks from the Pi

```sh
ssh -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -i ~/.ssh/cmcore_openbench cmcore@corbin-linux.local "whoami"
ssh -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -i ~/.ssh/cmcore_openbench cmcore@corbin-linux.local "sudo -n -l"
```

Save work before trying Shutdown in the Hub. Confirm the host becomes unreachable, then try Wake and verify it comes online. Wake requires firmware/NIC Wake-on-LAN support for the powered-off state; the Hub can confirm only that the packet was sent.
