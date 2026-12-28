# OpenBench integration

CMCore Hub connects to OpenBench using Ubuntu's existing
OpenSSH server, systemd and desktop user account.

No additional CMCore agent or dedicated user is required.

## Configuration

- Configure the OpenBench hostname, desktop username,
  MAC address and broadcast address in
  `~/.config/cmcore-hub/devices.json`.
- Store the Hub's SSH key at `~/.ssh/cmcore_openbench`.
- Authorize its public key under the OpenBench desktop account.
- Verify the OpenBench host key before establishing trust.
- Keep SSH password authentication disabled once key access
  has been verified.

## Power permissions

Use `sudo visudo -f /etc/sudoers.d/cm-core` to configure
the exact permitted commands for your desktop account.

Example:

```text
corbin ALL=(root) NOPASSWD: /usr/bin/systemctl poweroff, /usr/bin/systemctl reboot, /usr/bin/systemctl suspend
```

Validate the configuration with `sudo visudo -c`.

## Connection verification

From the Pi:

```sh
ssh -o BatchMode=yes -o IdentitiesOnly=yes \
    -o StrictHostKeyChecking=yes \
    -i ~/.ssh/cmcore_openbench \
    corbin@cm-ob.local whoami
```

Hardware monitoring uses native Linux system information.
Wake-on-LAN requires appropriate firmware and network support.

See [media controls](openbench-media.md) for desktop media setup.