# Trampled grass in the canopy simulation

`docs/todo.md`, "Trampled grass in the canopy simulation" (R3, Jahrmann's
force map). Walking now presses the plants down to either side of the path,
and they rise again over seconds, instead of only the per-blade push that
springs back at once (that push stays: it is the body parting the grass).

A second pass over the simulation grid (`shaders/canopy_trample.gdshader`,
two more 256² half-float SubViewports in `CanopySim.cs`) runs beside the
wind step. Per 0.25 m cell it holds:

- **Where the player passed closest**, as an offset from the cell (RG,
  premultiplied by the bend). Plants bend away from that point: walking a
  line, that is sideways, left of the path to the left and right of it to
  the right; standing, outwards. Updated only while the player comes nearer
  than at any pass so far (the bend that pass asked for is kept in A and
  decays with the bend), so the offset is the exact perpendicular to the
  path.
- **The bend** (B): while the feet are on the ground
  (`PlayerController.Grounded`; not jumping or flying), it rises within
  `PressTime` (0.1 s) to `TrampleDepth` (1.0) times
  `1 - smoothstep(0, TrampleRadius, distance)` (radius 0.6 m: deepest at the
  player, none at the rim), and decays to 1/e after `TrampleRecovery` (8 s).

Plants read it with one more bilinear fetch (`canopy_trample_bend`, used by
`grass_bend` after the gust sheen, so trails don't shine like gusts; every
plant height, flowers too).

### Why an offset, not a direction

The first version stored the bend vector per cell. Unit directions pointing
left and right blend to nothing between two cells, so plants right on the
path (when it ran between two rows of cells) and right under a standing
player stayed upright. The offset to the path is linear across it, zero on
the path, so blending cells gives each plant its own offset exactly. Plants
within ~2 cm of the path line go down in a random direction each
(`r`, per plant).

### Half-float rounding

Writing to the RGBA16F target drops the bits below half precision (towards
zero on the RX 6800). A slow decay changes a value by less than a step per
frame, so every frame lost a whole step: at 144 fps a 60 s recovery came out
as 12 s, and the 8 s default about 1.6x too fast, depending on frame rate.
The pass adds a random fraction of a step before writing (stochastic
rounding); the unit test checks a 30 s recovery to 1.5 % and fails without
it.

### Trample view

Key 0 (pause menu → Debug, `--trample-view`): like the wind view, the grass
hides and the ground shows the trail unlit as the plants read it: hue by
the direction they are pressed (colour wheel), brightness by the bend, with
the 0.25 m cell borders. The wind and trample views switch each other off.
`trample-view-standing.jpg`: standing at spawn, the plants pressed outwards
all round, deepest under the player, no dead spot in the middle.

## Images

`meadow-*`: default spawn and pose. `meadow-simoff-*`: `--canopy-sim=off`
(first version). `feet-*`: `--pitch=-60`, looking at the standing player's
feet (`feet-before-after.jpg`: before left, after right).

| pair | pixels differing |
|---|---|
| meadow before / after | 0.28 %: the key hint line (new text) and one blade tip at the player |
| meadow-simoff before / after | 0 (AE 0.06) |
| feet before / after | 1.4 %: the blades around the feet pressed outwards |

The plants read the wind simulation as before (an earlier version copied it
through the trample pass, one frame later: 1.4 % of the meadow differed).

## Cost

`--bench=5`, RX 6800, two runs each:

| | grass (ms) | frame with grass (ms) | wind simulation step (ms) |
|---|---|---|---|
| before | 0.638, 0.639 | 2.049, 2.051 | -0.001, -0.005 |
| after | 0.640, 0.640 | 2.054, 2.055 | 0.007, 0.007 |

About +0.002 ms grass (the extra fetch is in the compute pass, once per
blade) and +0.01 ms for the simulation step with its two passes. Noise
~0.005 ms. Budget 0.70 ms: OK. No shader errors.

## Tests

Unit test "Trampled canopy": standing, cells are pressed outwards by the
depth profile at their distance; walking 4 m along +x right between two
rows of cells, cells to either side bend to that side (less than 10 % along
the walk), less the further from the path, none beyond the radius, and
plants 4 cm either side of the path (bilinear, like the shader) bend to
their side by the full depth of the neighbouring cells; left alone, the
trail decays as exp(-t / recovery) for 30 s (1.5 %) and 1 s (10 %). Unit
tests 84/84; smoke `origin`, `teleports` and `menu` pass.

Screenshot runs abort or segfault at exit after saving the screenshot, with
the old code too (seen 2026-10-16, not caused by this change).
