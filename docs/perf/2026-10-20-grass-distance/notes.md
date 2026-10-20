# Grass draw distance: 180, 220, 260, 300 m

## What changed

Nothing by default: `--grass-distance=<m>` (new) sets the blades'
`GrassField.MaxDistance` (180 m) for a run, to measure longer draw distances.

## Setup

RX 6800 (RADV), `--fixed-fps 60 --disable-vsync -- --bench=5 --bench-quick
--pos=96.5,87.9 --yaw=74 --pitch=0 --grass-distance=<m>`: a spot facing a far
hill. Two runs each; they agree within 0.006 ms.

## Bench

| distance | grass ms (2 runs) | vs 180 m | compute ms | blades drawn | 1-segment blades | blade vertices |
|---|---|---|---|---|---|---|
| 180 m | 0.604 / 0.607 | – | 0.090 | 113 k | 38 k | 665 k |
| 220 m | 0.660 / 0.659 | +0.054 | 0.104 | 144 k | 69 k | 757 k |
| 260 m | 0.710 / 0.704 | +0.102 | 0.121 | 180 k | 105 k | 866 k |
| 300 m | 0.776 / 0.779 | +0.172 | 0.142 | 221 k | 146 k | 989 k |

Frame without grass 1.566–1.574 ms throughout. 260 and 300 m are over the
0.70 ms budget (measured at the default spawn, not here).

Every extra blade is a 1-segment blade (the tiers end at 100 m), and the
cost grows faster than the distance: the ring between r and r + dr holds
2πr·dr of ground. Per 40 m: +0.054, +0.048, +0.071 ms. About a fifth of
the extra cost is compute (culling all submitted blades: 726 k → 1.12 M).

## Image

`hill-180.png` … `hill-300.png` (PNGs gitignored). Against 180 m:

| | pixels differ | max difference | RMSE |
|---|---|---|---|
| 220 m | 32 791 (1.6 %) | – | 0.0028 |
| 260 m | 56 380 (2.7 %) | – | 0.0038 |
| 300 m | 76 470 (3.7 %) | 6.6 / 255 (luminance) | 0.0044 |

All in a band on the far hill, and faint: there the ground under the
blades already takes the canopy colour, so the far blades add only a little
texture. Side by side, 180 and 300 m crops of the hill are hard to tell apart.
Past ~268 m (WorldData's reach) the roots may leave the terrain by a few
centimetres; not visible at this distance.
