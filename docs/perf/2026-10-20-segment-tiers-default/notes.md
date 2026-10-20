# Default segment tiers: 16 near

## What changed

`GrassField.TierSegments` / `TierEnds` default from `5@25,2` to
`16@3.75,5@11,3@25,2@100,1`, chosen from the sweep in
`docs/perf/2026-10-20-segment-tiers` and checked in motion (no popping
seen at the 3.75 m switch).

## Bench

RX 6800 (RADV), default spawn, `--bench=5`, `--fixed-fps 60 --disable-vsync`.

| | grass ms | compute ms | blade vertices |
|---|---|---|---|
| before `5@25,2` | 0.662 / 0.663 | 0.072 | 724 k |
| after `16@3.75,5@11,3@25,2@100,1` | 0.648 / 0.648 (0.649) | 0.087 | 613 k |

Frame without grass 1.450 ms both times; with grass 2.112 → 2.100 ms.
A first after-run measured 0.633 with its own before/after frames 0.04 ms
apart (drift within the run), so two more were run: 0.648, 0.648.
Blades per tier: 2 148 / 9 536 / 22 842 / 33 768 / 36 135.

Budget stays 0.70 ms: 10 % above 0.648 would be 0.71.

## Image

`default-before.png` / `default-after.png`: 19 480 pixels differ (0.94 %),
RMSE 8.6 of 255, along blade edges, as intended (near blades bend more
smoothly, far ones lose segments). The after image matches the sweep's
screenshot of the same config pixel for pixel.
