# Tufts (Voronoi clumping)

**Change:** research doc G7, as Ghost of Tsushima does it (reported). Real
grass grows in tufts, so uniformly random blades read as a lawn. Each blade
now belongs to the tuft whose centre is nearest: one jittered point per
`clump_size` (0.6 m) cell, searched over the 3×3 neighbouring cells
(`grass_tuft` in `grass.gdshader`). Blades of a tuft share these traits:

- **Height:** up to ±40 % × `clump_height` (0.5). The canopy height used for
  shading stays the patch's, so tall tufts stand out and are lit.
- **Facing:** blades turn by `clump_facing` (0.6) to face out from the centre.
- **Splay:** blades lean outward by `clump_splay` (0.25).
- **Colour:** the tuft's random replaces the blade's own by `clump_color`
  (0.5) in the tip colour.

The traits fade out between 25 and 40 m (`clump_fade_start` / `clump_fade_end`),
where tufts are sub-pixel. Past that, blades skip the lookup entirely. All of
these are tunable in F7 → Blades → Tufts. `GrassField.MaxPlantHeight` includes
the tuft height, so the chunk bounds stay conservative.

**Images:** `before.png` / `after.png` at the default spawn, the same in morning
light. `lower-half-before-above-after.png` stacks the lower half. The near
field is clumpier and less even, with tufts of taller and lighter blades and
some blades leaning out. Past 40 m nothing changes.

Diff: 744 k pixels changed, 456 k by more than 8/255, mean 5.1/255; in
morning light 753 k changed, 603 k by more than 8/255, mean 9.0/255.

**Cost** (`--bench=5`, RX 6800, two runs each):

| | grass ms |
|---|---|
| before | 0.956 / 0.961 |
| first version: lookup everywhere, 2 hashes per cell | 1.106 / 1.108 (over the 1.08 budget) |
| **after:** 1 hash per cell (16 bits per axis), no lookup past 40 m | **1.043 / 1.042** |

+0.085 ms, within the budget.
