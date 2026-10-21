#!/bin/bash
# Volumetric cloud settings side by side: one game screenshot per setting, the sky cropped,
# labelled with its ID and settings, in a two-column grid.
#
#   tools/cloud_volumetric_compare.sh OUT.jpg PITCH "ID|prop=value,prop=value" ...
#
# Each setting string goes to `--volumetric=` (scripts/Clouds.cs); PITCH tilts the camera up (°).
# GODOT overrides the binary; the raw screenshots go to $TMPDIR (default /tmp)/cloud_compare.
set -e
out=$1; pitch=$2; shift 2
G=${GODOT:-$HOME/projects/Godot_v4.7.2/Godot_v4.7.2-stable_mono_linux.x86_64}
root=$(cd "$(dirname "$0")/.." && pwd)
D=${TMPDIR:-/tmp}/cloud_compare
mkdir -p "$D"
tiles=()
for spec in "$@"; do
  id=${spec%%|*}; set=${spec#*|}
  f=$D/$id.png
  (cd "$root" && timeout 120 "$G" --path . --fixed-fps 60 -- --clouds=volumetric --pitch="$pitch" \
    --volumetric="$set" --screenshot="$f" 2>&1 | grep -v leaked | grep -i -E 'error|shader' | head -5) || true
  magick "$f" -crop 1920x620+0+0 +repage -resize 50% -gravity northwest -fill yellow -pointsize 22 \
    -annotate +8+6 "$id: $set" "$D/$id-t.png"
  tiles+=("$D/$id-t.png")
done
magick montage "${tiles[@]}" -tile 2x -geometry +2+2 -background black "$out"
echo "$out"
