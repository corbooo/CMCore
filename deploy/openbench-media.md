# OpenBench media controls

The Hub uses the existing playerctl utility in corbin's logged-in desktop session. The root-owned wrapper is an allowlisted command, not an agent or a service. It accepts only status, previous, play-pause and next. The sudoers file grants these exact commands as corbin, not root, and does not grant a general shell. This installation assumes the verified UID 1000 and /usr/bin/playerctl.

## Install from Windows

Run from the Hub repository (the existing SSH alias is openbench):

```powershell
ssh openbench 'install -d -m 700 ~/.cache/cmcore-media-setup'
scp deploy/cmcore-media.sh deploy/cmcore-hub-media.sudoers openbench:~/.cache/cmcore-media-setup/
ssh openbench
```

Then on OpenBench as corbin:

```sh
cd ~/.cache/cmcore-media-setup
sed -i 's/\r$//' cmcore-media.sh cmcore-hub-media.sudoers
sudo visudo -cf cmcore-hub-media.sudoers &&
sudo install -o root -g root -m 0755 cmcore-media.sh /usr/local/bin/cmcore-media &&
sudo install -o root -g root -m 0440 cmcore-hub-media.sudoers /etc/sudoers.d/cmcore-hub-media &&
sudo visudo -c

# After the validation succeeds:
cd ~
rm ~/.cache/cmcore-media-setup/cmcore-media.sh ~/.cache/cmcore-media-setup/cmcore-hub-media.sudoers
rmdir ~/.cache/cmcore-media-setup
```

Keep the existing power rules and personal SSH setup unchanged. From the Pi:

```sh
ssh -i ~/.ssh/cmcore_openbench cmcore@corbin-linux.local "sudo -n -u corbin /usr/local/bin/cmcore-media status"
```

Start a media player on OpenBench and expect READY, playback state, player, artist and track. Some media players do not support next or previous; missing session or player is handled separately. The Hub polls only when its media page is open; no new background agent runs on OpenBench.
