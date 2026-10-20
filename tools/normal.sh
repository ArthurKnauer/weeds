#!/usr/bin/env bash
# Launches the game normally
set -euo pipefail
GODOT="${GODOT:-$HOME/projects/Godot_v4.7.2/Godot_v4.7.2-stable_mono_linux.x86_64}"
cd "$(dirname "$0")/.."
dotnet build -nologo -v quiet
exec "$GODOT" --path . -- "$@"
