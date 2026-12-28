#!/bin/sh
# Root-owned allowlisted bridge into desktopuser's existing desktop session.
set -eu

[ "$#" -eq 1 ] || exit 2
case "$1" in
    status|previous|play-pause|next) ;;
    *) exit 2 ;;
esac

[ "$(/usr/bin/id -u)" -eq 1000 ] || exit 1
export XDG_RUNTIME_DIR=/run/user/1000
export DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/1000/bus

if [ ! -S "$XDG_RUNTIME_DIR/bus" ]; then
    printf 'NO_SESSION\n'
    exit 0
fi

if [ ! -x /usr/bin/playerctl ]; then
    printf 'UNAVAILABLE\n'
    exit 0
fi

player=$(/usr/bin/playerctl -l 2>/dev/null | /usr/bin/head -n 1)
if [ -z "$player" ]; then
    printf 'NO_PLAYER\n'
    exit 0
fi

if [ "$1" != status ]; then
    if ! /usr/bin/playerctl --player="$player" "$1" >/dev/null 2>&1; then
        printf 'ACTION_FAILED\n'
        exit 0
    fi
fi

playback=$(/usr/bin/playerctl --player="$player" status 2>/dev/null) || {
    printf 'UNAVAILABLE\n'
    exit 0
}
artist=$(/usr/bin/playerctl --player="$player" metadata artist 2>/dev/null || :)
track=$(/usr/bin/playerctl --player="$player" metadata title 2>/dev/null || :)

single_line() { printf '%s' "$1" | /usr/bin/tr '\r\n' ' '; }

printf 'READY\n'
single_line "$playback"; printf '\n'
single_line "$player"; printf '\n'
single_line "$artist"; printf '\n'
single_line "$track"; printf '\n'
