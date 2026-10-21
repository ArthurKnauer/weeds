#!/bin/bash
# Compare cloud detail settings on slices: tools/cloud_slice.py's result panel per setting,
# two per row, each labelled with a big ID and its options. Slices run in parallel, at low
# priority, with a 200 m slab so cyan marks pieces that truly float free.
#
#   tools/cloud_slice_compare.sh <coarse.vdb> <box> <out.png> "A|--cell 2000 --relief 1200" "B|..." ...
#
# Keep IDs unique across a session (A, B, ... then E, F, ...) so a letter always means one setting.
set -e
vdb=$1; box=$2; out=$3; shift 3
tools=$(dirname "$(readlink -f "$0")")
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
font=$(fc-match -f '%{file}' 'DejaVu Sans:bold')
for spec in "$@"; do
  id=${spec%%|*}; args=${spec#*|}
  # shellcheck disable=SC2086  # the options are meant to split
  nice -n 19 python3 "$tools/cloud_slice.py" --vdb "$vdb" --box "$box" --out "$tmp/$id.png" --slab 100 $args \
    | sed "s/.*;/$id:/" &
done
wait
tiles=()
for spec in "$@"; do
  id=${spec%%|*}; args=${spec#*|}
  w=$(magick identify -format %w "$tmp/$id.png"); h=$(magick identify -format %h "$tmp/$id.png")
  pw=$(( (w - 12) / 4 ))  # four panels, 4 px apart: the last one is the result
  magick "$tmp/$id.png" -crop "${pw}x${h}+$((w - pw))+0" +repage -font "$font" -fill white -pointsize 40 \
    -gravity northwest -annotate +10+6 "$id" -gravity north -background white -splice 0x22 -pointsize 12 \
    -fill black -annotate +0+4 "$args" "$tmp/tile_$id.png"
  tiles+=("$tmp/tile_$id.png")
done
rows=()
for ((i = 0; i < ${#tiles[@]}; i += 2)); do
  magick "${tiles[@]:i:2}" +append "$tmp/row_$i.png"; rows+=("$tmp/row_$i.png")
done
magick "${rows[@]}" -append +repage "$out"
