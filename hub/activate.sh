#!/usr/bin/env bash
set -euo pipefail

stage=$(cd -- "$(dirname -- "$0")" && pwd)
root=$(dirname -- "$stage")
active="$root/hub-linux-arm64"
next="$stage/hub-linux-arm64"
backup="$root/hub-linux-arm64.backup-$(date +%Y%m%d-%H%M%S)-${stage##*-}"
service=cmcore-hub

wait_healthy() {
    local previous="" pid="" healthy=0 i

    for ((i=0; i<15; i++)); do
        if systemctl is-active --quiet "$service" &&
           pid=$(systemctl show "$service" -p MainPID --value) &&
           [[ -n "$pid" && "$pid" != 0 ]] &&
           curl -fsS --max-time 2 http://127.0.0.1:5080/ -o /dev/null; then

            if [[ "$pid" == "$previous" ]]; then
                healthy=$((healthy + 1))
            else
                healthy=1
            fi

            previous="$pid"

            if (( healthy >= 3 )); then
                return 0
            fi
        else
            healthy=0
            previous=""
        fi

        sleep 2
    done

    return 1
}

rollback() {
    local status=$?
    trap - EXIT

    echo "Deployment failed. Restoring previous version..." >&2

    if [[ -d "$backup" ]]; then
        if ! sudo systemctl stop "$service" ||
           { [[ -e "$active" ]] && ! mv -T -- "$active" "$stage/failed"; } ||
           ! mv -T -- "$backup" "$active"; then
            echo "Rollback needs manual recovery. Inspect $root" >&2
            exit "$status"
        fi
    fi

    sudo systemctl reset-failed "$service" || true

    if sudo systemctl start "$service" && wait_healthy; then
        echo "Previous version restored."
    else
        echo "Rollback health check failed. Inspect journalctl -u $service." >&2
    fi

    exit "$status"
}

# Prevent simultaneous deployments.
exec 9>"$root/.deploy.lock"
flock -n 9 || { echo "Another deployment is running."; exit 1; }

# Validate both versions before stopping the service.
[[ -x "$active/CMCore.Hub" && ! -e "$backup" ]]

[[ -f "$next/CMCore.Hub" &&
   -f "$next/CMCore.Hub.dll" &&
   -f "$next/CMCore.Hub.runtimeconfig.json" &&
   -d "$next/wwwroot" ]]

chmod +x "$next/CMCore.Hub"

systemctl is-active --quiet "$service"
curl -fsS --max-time 2 http://127.0.0.1:5080/ -o /dev/null
sudo -v

# Automatically recover if activation fails.
trap rollback EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP

sudo systemctl stop "$service"

mv -T -- "$active" "$backup"
mv -T -- "$next" "$active"

sudo systemctl start "$service"
wait_healthy

trap - EXIT INT TERM HUP

echo "Deployment successful. Backup: $backup"

# Retain only the previous working deployment.
for old_backup in "$root"/hub-linux-arm64.backup-*; do
    [[ -d "$old_backup" && ! -L "$old_backup" && "$old_backup" != "$backup" ]] || continue

    [[ "${old_backup##*/}" =~ ^hub-linux-arm64\.backup-[0-9]{8}-[0-9]{6}(-[0-9a-f]{32})?$ ]] || continue

    rm -rf -- "$old_backup" ||
        echo "Warning: Could not remove $old_backup" >&2
done

# Remove completed staging files.
rm -- "$stage/activate.sh" &&
rmdir -- "$stage" ||
echo "Staging folder left at $stage"