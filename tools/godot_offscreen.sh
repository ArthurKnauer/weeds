#!/usr/bin/env bash
# Runs Godot on the real GPU inside a headless gamescope: no window on the
# desktop, so it can't take keyboard or mouse focus. Arguments go to Godot:
#   tools/godot_offscreen.sh --path . --fixed-fps 60 -- --windowed --background --screenshot=/tmp/a.png
# GODOT overrides the binary, XDG_DATA_HOME the data folder (never the player's).
set -u
GODOT=${GODOT:-/home/ak/projects/Godot_v4.8/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64}
command -v gamescope >/dev/null || { echo "godot_offscreen: gamescope is not installed" >&2; exit 127; }
[ -x "$GODOT" ] || { echo "godot_offscreen: no Godot at $GODOT (set GODOT)" >&2; exit 127; }

data=${XDG_DATA_HOME:-$HOME/.local/share}
[ "$data" = "$HOME/.local/share" ] && data=$HOME/.cache/meadow-offscreen
mkdir -p "$data"

# gamescope always exits with 0: Godot's own exit code comes back through a file.
status=$(mktemp)
trap 'rm -f "$status"' EXIT

# -r 1000: at the default 60 Hz the GPU clocks down and the bench reads up to 50 % too high.
# No WAYLAND_DISPLAY and the x11 driver: Godot can only reach gamescope's display, not the desktop's.
gamescope --backend headless -W 1600 -H 900 -r 1000 -- \
    env -u WAYLAND_DISPLAY XDG_DATA_HOME="$data" STATUS_FILE="$status" \
    bash -c '"$@"; echo $? > "$STATUS_FILE"' _ "$GODOT" --display-driver x11 "$@"

code=$(cat "$status")
[ -n "$code" ] || { echo "godot_offscreen: Godot did not finish" >&2; exit 1; }
exit "$code"
