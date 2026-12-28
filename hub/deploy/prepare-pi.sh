#!/bin/bash
set -euo pipefail
umask 077

dir="$HOME/.config/cmcore-hub"
mkdir -p "$dir" "$HOME/.local/bin"
chmod 700 "$dir"

if [[ ! -e "$dir/devices.json" ]]; then
    python3 - "$HOME/cmcore-hub/hub-linux-arm64/appsettings.json" "$dir/devices.json" <<'PY'
import json, sys, os

with open(sys.argv[1], encoding="utf-8-sig") as source:
    devices = json.load(source)["Devices"]

if not all(devices.get(k, {}).get("Host") for k in ("Windows", "OpenBench", "SamsungTv")):
    raise SystemExit("Missing live device settings. Stop before deploying.")

if not devices["OpenBench"].get("User", "").strip():
    raise SystemExit("Missing OpenBench username. Stop before deploying.")

with open(sys.argv[2] + ".tmp", "w") as target:
    json.dump({"Devices": devices}, target, indent=2)

os.replace(sys.argv[2] + ".tmp", sys.argv[2])
PY
fi

chmod 600 "$dir/devices.json"
install -m 700 "$(dirname "$0")/cmcore-pi.py" "$HOME/.local/bin/cmcore-pi"

echo "Local configuration and Pi control helper are ready."