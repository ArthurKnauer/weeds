#!/usr/bin/env bash
# Launches the game in front of a large rock with occlusion culling on, to look
# at what the depth pyramid culls (docs/perf/2026-10-19-hzb-probe):
#   O        switches occlusion culling off and on
#   Shift+H  shows the pyramid (levels 0, 2, 4, 6, then off)
#   H        freezes the culling (and the pyramid); HZB-hidden blades turn red
#   Ctrl+H   draws each blade as a line as tall as its culling radius (red where hidden while frozen)
#   F        flies, to look behind the rock
# Extra arguments go to the game, e.g. `tools/hzb_rock.sh --msaa=off`
# (later flags win). GODOT overrides the Godot binary.
set -euo pipefail
GODOT="${GODOT:-$HOME/projects/Godot_v4.7.2/Godot_v4.7.2-stable_mono_linux.x86_64}"
cd "$(dirname "$0")/.."
dotnet build -nologo -v quiet
exec "$GODOT" --path . -- --occlusion --preset=large-rocks --pos=-2.2,-12.2 --yaw=0 --pitch=-13 "$@"
