# Relit tower at 3× size

## What changed

`CloudField.TowerScale` (default 3; F7 → Sky → Relit tower → "size")
multiplies the card's size in metres: the tower is now 32.7 km wide and
28.8 km tall at 35 km (as baked: 10.9 × 9.6 km). Taller than real
cumulonimbus (tops ~12–16 km), chosen for the look. Same texture, so the
card is magnified: 512 texels over ~2× as many screen pixels at 35 km.
Cost unchanged in kind (one more large card in the sky loop's fill, which
it already had); no bench, a placement change.

## Image

Before = `docs/perf/2026-10-21-backlit-rim-tower/*-after.png` (scale 1),
after = scale 3, same poses (`--tower-bearing=B --yaw=-B --pitch=8`).
Pixels changed by more than 3 levels: `default` 234 347, `tower-110`
148 952, `tower-200` 154 724, `tower-290` 743 625; all in the sky except at
200° (1 632 below 55 % of the frame: the base sits lower on screen) and 290°
(435 012: the tower beside the sun changes the sun shafts over the grass).
`views-before-after.jpg`: default, 290°, 200° (before left).
`panel.png` (gitignored): the new slider in F7 → Sky.
