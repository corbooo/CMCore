#!/bin/sh

URL="http://127.0.0.1:5080"

while true; do
    until curl -fs --max-time 3 "$URL" -o /dev/null; do
        sleep 2
    done

    chromium \
        --kiosk \
        --no-first-run \
        --no-default-browser-check \
        --password-store=basic \
        --user-data-dir="$HOME/.local/share/cmcore-kiosk" \
        "$URL" && exit 0

    sleep 5
done