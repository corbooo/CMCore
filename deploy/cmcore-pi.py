#!/usr/bin/python3
"""Restricted SSH entry point. Only fixed display operations and local metrics."""
import fcntl
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path("/sys/class/backlight")
STATE = Path.home() / ".config/cmcore-hub"


def display(action):
    devices = list(ROOT.glob("*"))
    if len(devices) != 1:
        if action != "status":
            raise ValueError("Backlight unavailable")
        return "unavailable"
    device = devices[0]
    maximum = int((device / "max_brightness").read_text())
    current = lambda: int((device / "brightness").read_text())
    saved = STATE / "screen-level"
    level = current()
    if action == "sleep" and level > 0:
        saved.write_text(str(level))
        target = 0
    elif action == "wake" and level == 0:
        target = int(saved.read_text()) if saved.exists() else round(maximum * .75)
        target = max(1, min(maximum, target))
    else:
        target = None
    if target is not None:
        subprocess.run(["/usr/bin/brightnessctl", "--quiet", "--device", device.name,
                        "set", str(target)], check=True, timeout=4)
        if (current() == 0) != (target == 0):
            raise ValueError("Backlight did not respond")
    return "asleep" if current() == 0 else f"{round(100 * current() / maximum)}%"


def status(action):
    STATE.mkdir(mode=0o700, parents=True, exist_ok=True)
    with (STATE / "control.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        screen = display(action)
    uptime = int(float(Path("/proc/uptime").read_text().split()[0]) / 60)
    memory = next(int(line.split()[1]) for line in Path("/proc/meminfo").read_text().splitlines()
                  if line.startswith("MemAvailable:"))
    sensor = Path("/sys/class/thermal/thermal_zone0/temp")
    temp = f"{int(sensor.read_text()) / 1000:.1f} °C" if sensor.exists() else "unavailable"
    active = subprocess.run(["/usr/bin/systemctl", "is-active", "--quiet", "cmcore-hub"],
                            timeout=3).returncode == 0
    print(f"Hub service   {'Active' if active else 'Check service'}")
    print(f"Display   {screen}")
    print(f"CPU   {temp}")
    print(f"Free RAM   {memory / 1048576:.1f} GiB")
    print(f"Free disk   {shutil.disk_usage('/').free / 2**30:.1f} GiB")
    print(f"Uptime   {uptime // 60} h {uptime % 60} min")


if __name__ == "__main__":
    command = os.environ.get("SSH_ORIGINAL_COMMAND", "")
    if command not in ("status", "wake", "sleep"):
        sys.exit("Unsupported Hub command")
    try:
        status(command)
    except (OSError, ValueError, subprocess.SubprocessError, StopIteration):
        sys.exit("Check Hub status and backlight permissions")
