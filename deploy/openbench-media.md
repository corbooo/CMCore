# OpenBench media controls

CMCore Hub controls media through playerctl in the logged-in
Ubuntu desktop session.

The Hub connects as the desktop user and executes the media
wrapper directly. No additional account, service or sudoers
rule is required.

## Installation

From Windows, inside the Hub repository:

```powershell
scp deploy/cmcore-media.sh cm-ob:~/cmcore-media.sh
ssh cm-ob
```

On OpenBench:

```sh
sed -i 's/\r$//' ~/cmcore-media.sh
sudo install -o root -g root -m 0755 \
    ~/cmcore-media.sh /usr/local/bin/cmcore-media
rm ~/cmcore-media.sh
```

Ensure playerctl is installed and the wrapper's configured
desktop UID matches the output of `id -u`.

## Verification

Start media playback on OpenBench and run from the Pi:

```sh
ssh -o BatchMode=yes -o IdentitiesOnly=yes \
    -o StrictHostKeyChecking=yes \
    -i ~/.ssh/cmcore_openbench \
    corbin@cm-ob.local /usr/local/bin/cmcore-media status
```

The expected output begins with READY, followed by playback
state, player, artist and track.

Supported commands are status, previous, play-pause and next.