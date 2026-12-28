# Connect the Pi to Windows and Android

Use the Pi login that runs the Hub. The clients each use a restricted public key. The SSH helper accepts only status, wake and sleep. Wake and sleep refer to the **display**. No new server port or sudo grant is needed. Keep your ordinary pi alias and admin key separate.

Run the README migration first. Run the following from Windows PowerShell. Stop on errors.

## Windows

1. Run `ssh cm-pi 'id -un; hostname -I; ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub'` through your trusted admin connection. Verify the name, LAN IPv4 address and SHA256 fingerprint. Reserve the IP on the router for Android.
2. Generate a separate key. Do not overwrite any existing key. For a passphrase-protected key use ssh-agent so BatchMode can access it.

```powershell
ssh-keygen -t ed25519 -f "$HOME/.ssh/cmcore_pi_display" -C cmcore-display
Get-Content "$HOME/.ssh/cmcore_pi_display.pub" | ssh cm-pi 'bash ~/.cache/cmcore-setup/authorize-client.sh'
```

3. Add this block to your Windows user SSH config before any general wildcard rules. Substitute your verified values.

```text
Host cmcore-pi
    HostName PI_ADDRESS
    User PI_USER
    IdentityFile ~/.ssh/cmcore_pi_display
    IdentitiesOnly yes
    HostKeyAlgorithms ssh-ed25519
    ClearAllForwardings yes
    ForwardAgent no
```

4. Run `ssh cmcore-pi status` and check any first-use fingerprint against step 1. Then run `ssh -o BatchMode=yes cmcore-pi status`. Both should show Hub readings. Run `ssh cmcore-pi whoami`. It must reject the command. If it prints an account name, stop and check key restrictions and SSH configuration. Never copy the admin private key into the app.

## Android

In mobile Settings choose **Share SSH public key**. Copy the single OpenSSH public key line onto the Windows clipboard. Check the key belongs to this phone. In PowerShell run:

```powershell
$public = (Get-Clipboard -Raw).Trim()
if ($public -notmatch '^ssh-rsa [A-Za-z0-9+/]+=*( [^\r\n]+)?$') { throw 'Expected the mobile public key.' }
$public | ssh cm-pi 'bash ~/.cache/cmcore-setup/authorize-client.sh'
```

In Hub → Connection settings, enter the Pi IPv4, username and complete SHA256 fingerprint from step 1. Tap Verify and save. Test status and both display buttons. The Hub screen can take one UI tick (about three seconds) to follow a remote display change.

If a key is already present, inspect its existing entry locally. Do not authorize the same key both with and without restrictions. To revoke access remove only the matching restricted key line from ~/.ssh/authorized_keys, keeping your working admin session open. If SSH uses a custom AuthorizedKeysFile, have the administrator install the restricted entry there instead.
