# One tip vertex per blade (R8)

**Change:** `GrassBladeMesh` ends the blade strip in a single vertex at
UV (0.5, 1) instead of two. The shader tapers the width to 0 at the tip
(`pow(1 - t, blade_taper)`), so the two old tip vertices sat on the same
point and the last quad was a triangle plus a degenerate one. Now the mesh has
`2 * segments + 1` vertices and `2 * segments - 1` triangles: near blades
(5 segments) 11 vertices / 9 triangles instead of 12 / 10, far blades
(2 segments) 5 / 3 instead of 6 / 4.

`width_strips` (experimental, off, rejected once:
docs/visual/2026-10-14-pixel-width-strips) gave the tip a width; with one tip
vertex its last segment is pointed again, so the strip loses a little area
there. Accepted rather than keeping a second mesh for an option that is off;
noted at the uniform.

**Bench** (`--bench=5`, RX 6800, 1600x900, Balanced, golden hour; two runs each):

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.670 / 2.673 ms | 1.285 / 1.288 ms | 1.385 / 1.385 ms |
| after | 2.590 / 2.584 ms | 1.287 / 1.286 ms | 1.303 / 1.298 ms |

**−0.084 ms** grass cost (−6 %), for 706 632 blades submitted (unchanged).
Noise between runs: ≤ 0.006 ms. No shader errors. Budget lowered from 1.52 to
1.43 ms (10 % above 1.30).

**Images:** `before.png` / `after.png` (golden hour) and `before-morning.png`
/ `after-morning.png` (`--lighting=Morning`). Two identical before runs match
pixel for pixel. Before vs after: 112 k (golden hour) and 133 k (morning) of
1.44 M pixels differ, max 138 / 178 levels, mean 4.8 / 4.9 levels over the
differing pixels; 1.3 % / 1.7 % differ by more than 8 levels. Only grass, from
the far field down to the camera; mean brightness 106.25 → 106.18.

Cause: the tip **normal**. The vertex shader rounds the normal by
`UV.x - 0.5`; the old last triangle used the *left* tip vertex (UV.x 0), so
every tip was lit with its normal rounded toward one edge. The single tip at
UV.x 0.5 has the centred normal, so the tip shades symmetrically like the
rest of the blade (its centre line interpolates between the two edge
normals). Proof: the same mesh with the tip vertex at UV.x 0 reproduces the
old image pixel for pixel (0 differing pixels). Positions are unchanged
(width 0 at t = 1 either way). By eye the tips look the same; the old
one-sided highlight was an artefact, not a look to keep.

**Tests:** unit tests 70/70, including the new "Grass blade ends in one tip
vertex" (1, 2 and 5 segments: vertex and triangle counts, one tip vertex at
UV (0.5, 1), every triangle non-degenerate with the quads' winding). It
failed before the change.
