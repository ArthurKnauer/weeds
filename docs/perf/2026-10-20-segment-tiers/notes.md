# Segment tiers: how many, and how many segments near

## What changed

The GPU-driven blades had two segment tiers: 5 segments (11 vertices) up to
`FarBladeDistance` 25 m, 2 segments (5 vertices) beyond. Now there are 1 to 8
tiers (`SegmentTiers`; exports `TierSegments` 5, 2 and `TierEnds` 25; the
optional `TierHeightReference` scales each blade's ends by its drawn height).
Each tier is one blade mesh and two indirect draws (with and without shadows), so the
compute shader's 4 fixed classes became 2 per tier: per-batch counts and the
scans in passes 2 and 3 loop over the classes, and each class's buffers are
generated bindings. The defaults reproduce the old tiers.

Measuring flags: `--segment-tiers=10@6,4@25,2` (segments@end m, …,
segments), `--tier-height=<m>`, and `--bench-quick` (only with and without the
grass).

Found on the way: the "hidden" flag (16) collided with class 15's stored value
(1 + class) once there were 8 tiers, and that tier's blades vanished. Now 256,
with a test that 8 tiers draw as many blades as 1.

## Setup

RX 6800 (RADV), default spawn, `--fixed-fps 60 --disable-vsync`, GPU medians.
The default config: full bench (`--bench=5`). The sweep:
`--bench=5 --bench-quick`, two runs each; the two runs agree within 0.004 ms.

## Default config: same cost, same image

| | grass ms (2 runs) | compute ms |
|---|---|---|
| before (2 fixed tiers) | 0.662 / 0.661 | 0.072 |
| after, `5@25,2` | 0.660 / 0.664 | 0.072 |

`default-before.png` / `default-after.png`: identical (0 pixels differ).
The first version of the generic passes cost 0.013 ms more compute: pass 1
worked out the blade height twice, pass 2 read the counts with a stride.
Both fixed before these numbers.

## Where the blades are

Drawn blades at the spawn by horizontal distance (8 tiers of 2 segments
each as a histogram; 103 840 blades):

| m | 0–2 | 2–4 | 4–8 | 8–16 | 16–32 | 32–64 | 64–128 | 128+ |
|---|---|---|---|---|---|---|---|---|
| blades | 466 | 1 976 | 5 344 | 12 876 | 21 822 | 16 916 | 20 927 | 23 513 |

Only 2.4 % are nearer than 4 m. Doubling the segments of every blade within 25 m
(`10@25,2`) therefore doubles them for a third of the field, while the
blades that show the bend are a few percent.

## Model

A curve drawn with n straight pieces is off by about L²κ / 8n²; on screen
that divides by the distance, so for a fixed error in pixels
n = c / √d (d from the eye; `tiers_model.py`). Today's 2 segments from
25 m means c ≈ 10: 10 segments are needed within ~1 m, 5 from ~4 m,
3 from ~11 m, 1 from ~100 m. The model picks, for a number of tiers T, the
segment counts with the fewest vertices; its vertex counts match the bench
within 1 %. Cost ≈ 0.59 ms + 0.42 ns per blade vertex (from `2`: 513 k,
0.592 ms and `16`: 3.31 M, 1.775 ms).

## Sweep

Image error: RMSE per pixel (colour difference on a 0–255 scale, squared,
averaged, square root) between a config's screenshot and one with every blade
drawn with 16 segments (`16`), the same frame from the same spot. It counts
any change a pixel or two along the blade edges, not what is noticeable,
and 16 segments are only a stand-in for the true curve. Bands of the
1080-row frame: rows 960–1080 hold the blades within ~4 m (`16@3.75,…`
matches the reference there), rows 720–960 those at ~4–8 m. One still frame:
it does not show popping where a blade changes tier while walking.

| config | tiers | vertices | grass ms | compute ms | error 4–8 m | error < 4 m |
|---|---|---|---|---|---|---|
| `16` (reference) | 1 | 3 313 k | 1.775 | 0.070 | 0 | 0 |
| `10` | 1 | 2 110 k | 1.256 | 0.070 | 5.49 | 4.11 |
| `2` | 1 | 513 k | 0.592 | 0.070 | 26.85 | 20.94 |
| **`5@25,2` (today)** | 2 | 716 k | **0.661** | 0.072 | 14.54 | 10.76 |
| `5@25,1` | 2 | 591 k | 0.606 | 0.073 | 14.54 | 10.76 |
| `10@25,2` | 2 | 1 055 k | 0.795 | 0.072 | 5.49 | 4.11 |
| `10@11,3` | 2 | 875 k | 0.743 | 0.072 | 5.49 | 4.11 |
| `5@25,2@100,1` | 3 | 648 k | 0.642 | 0.079 | 14.54 | 10.76 |
| `10@6,4@25,2` | 3 | 712 k | 0.678 | 0.079 | 5.70 | 4.11 |
| `16@3.75,5@25,2` | 3 | 763 k | 0.697 | 0.079 | 6.19 | 0.54 |
| `4@11,3@25,2@100,1` | 4 | 534 k | 0.609 | – | 17.89 | 13.45 |
| `5@11,3@25,2@100,1` | 4 | 558 k | 0.620 | 0.082 | 14.54 | 10.76 |
| `10@6,4@25,2@100,1` | 4 | 643 k | 0.654 | 0.082 | 5.70 | 4.11 |
| `10@7.7,5@22,3@49,2` | 4 | 812 k | 0.724 | 0.081 | 5.50 | 4.11 |
| `10@11,6@25,4@100,2` | 4 | 1 000 k | 0.795 | 0.081 | 5.49 | 4.11 |
| `16@3.75,5@11,3@100,1` | 4 | 668 k | 0.668 | 0.081 | 6.19 | 0.54 |
| `16@8,7@25,4@100,2` | 4 | 1 115 k | 0.850 (1 run) | 0.081 | 0.19 | 0.00 |
| `5@6,4@11,3@25,2@100,1` | 5 | 545 k | 0.619 | 0.087 | 14.61 | 10.76 |
| `8@3.75,5@11,3@25,2@100,1` | 5 | 571 k | 0.645 | – | 9.34 | 5.76 |
| `10@3.75,5@11,3@25,2@100,1` | 5 | 579 k | 0.638 | 0.087 | 7.94 | 4.14 |
| **`16@3.75,5@11,3@25,2@100,1`** | 5 | 605 k | **0.650** | 0.087 | 6.19 | 0.54 |
| `32@3.75,5@11,3@25,2@100,1` | 5 | 674 k | 0.699 | – | 6.97 | 2.64 (vs 16) |
| `16@3.75,10@8,7@16,5@25,4@100,2` | 5 | 993 k | 0.795 | 0.088 | 2.29 | 0.13 |
| `16@3.75,10@11,6@25,4@100,2` | 5 | 1 026 k | 0.808 | 0.087 | 2.28 | 0.13 |
| `10@2.4,6@6,4@11,3@25,2@100,1` | 6 | 562 k | 0.622 | 0.088 | 9.27 | 5.25 |
| `16@1.5,7@6,4@11,3@25,2@100,1` | 6 | 570 k | 0.627 | 0.088 | 9.58 | 6.71 |
| `10@1.5,7@2.4,6@3.75,5@6,4@11,3@25,2@100,1` | 8 | 552 k | 0.621 | 0.121 | 11.35 | 7.28 |

By height (`--tier-height`; the ends hold for a blade that tall, clamped
to 4× either way):

| config | height ref | vertices | grass ms | error 4–8 m | error < 4 m |
|---|---|---|---|---|---|
| `10@6,4@25,2@100,1` | none | 643 k | 0.654 | 5.70 | 4.11 |
| | 0.825 m (`blade_height`) | 654 k | 0.665 | 5.57 | 4.15 |
| | 1.2 m | 563 k | 0.621 | 6.48 | 5.33 |
| `16@3.75,5@11,3@25,2@100,1` | none | 605 k | 0.650 | 6.19 | 0.54 |
| | 0.825 m | 633 k | 0.666 | 3.77 | 3.40 |
| | 1.2 m | 540 k | 0.622 | 7.08 | 4.26 |

Cost of tiers by themselves: `2` cut into 8 tiers of 2 segments draws the
same blades for 0.013 ms more (0.592 → 0.605), about 0.002 ms a tier,
although the compute timestamps grow by 0.051 ms (0.070 → 0.121).
Compute per tier count: 0.070 (1–2), 0.079 (3), 0.082 (4), 0.087 (5),
0.088 (6), 0.121 (8). The two images differ in 308 pixels (0.015 %), in a band
at mid distance: the draw order between the classes changed, not the blades.

## Findings

- **Cost is mostly per blade.** 2 segments everywhere costs 0.592 ms; every
  tiered config here lies between 0.61 and 0.70 ms. A blade vertex costs
  ~0.42 ns. 16 segments on every blade cost 1.775 ms (+1.11 ms over today).
- **Near segments are cheap once tiered**: the 16-segment tier up to 3.75 m
  holds ~1 % of the drawn blades. `16@3.75,5@11,3@25,2@100,1` costs 0.650 ms
  (today 0.661): within 4 m it matches the reference (0.54 vs today's
  10.76), at 4–8 m it has 6.19 (today 14.54).
- **Tier count sweet spot: 4 tiers with 10 near, 5 with 16 near.** More tiers
  keep getting a little cheaper only by pulling the near tier closer, which
  costs near quality (16 near, 6 tiers: 0.627 ms but 6.71 within 4 m).
- **The starting count is a weak lever** (same tiers behind it): 4 → 0.609,
  8 → 0.645, 16 → 0.650, 32 → 0.699 ms. For quality presets, blade density,
  draw distance and the far tiers move more. Measured on the RX 6800 only;
  a GPU with weaker vertex throughput may weigh vertices more.
- **By height trades, it doesn't win outright**: a low reference keeps short
  near blades from their full segments, a high one is cheaper but blurrier.
- **1-segment far blades** (the todo item), GPU-driven: `5@25,1` −0.055 ms;
  as a last tier from 100 m, −0.02 ms at no change in the bands above.
