#!/bin/bash
# Read one public key from stdin. Never grant an interactive shell.
set -euo pipefail
umask 077
read -r type blob comment
case "$type" in ssh-ed25519|ssh-rsa) ;; *) echo 'Expected an OpenSSH public key.' >&2; exit 1;; esac
[[ "$blob" =~ ^[A-Za-z0-9+/]+=*$ ]]
printf '%s %s\n' "$type" "$blob" | ssh-keygen -lf -
helper="$HOME/.local/bin/cmcore-pi"
[[ -x "$helper" && "$helper" =~ ^/[A-Za-z0-9_./-]+$ ]]
mkdir -p "$HOME/.ssh"
file="$HOME/.ssh/authorized_keys"
touch "$file"
chmod 700 "$HOME/.ssh"
chmod 600 "$file"
exec 9>>"$file"
flock 9
if grep -Fq -- "$blob" "$file"; then
    echo 'Key already present. Check its restrictions before continuing.' >&2
    exit 1
fi
printf '\nrestrict,command="/usr/bin/python3 -I %s" %s %s cmcore-display\n' "$helper" "$type" "$blob" >&9
