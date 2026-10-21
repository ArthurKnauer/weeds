# Dark edges where relit towers overlap

Where one tower is drawn in front of another, the front one has a dark,
bluish outline. Question: is the background behind the transparent card
black instead of grey/white, or something else?

## Candidates, measured

Views: `--tower-bearing=B --yaw=-B --pitch=8`, B = 110 (front light), 200
(side), 290 (back), and the default view; crops in `rim-110-cause.jpg`
(1:1 region 400×250 at 1150,250 of the 110 view, 2×).

| candidate | test | result |
|---|---|---|
| background black / compositing | read the shader | consistent: premultiplied bake over black, `cloud + col × (1 − alpha)`, haze `mix(cloud, horizon × alpha, …)` stays premultiplied |
| order of the cards | `CloudField` | sorted back to front by distance every frame |
| cloud-on-cloud shadow | `--tower-shadows=off` | outline unchanged |
| sRGB storage + filtering at mip 0 | — | the GPU decodes sRGB texels before filtering: colour and alpha filtered alike |
| Godot's mipmaps | lod forced to 0; Python on the imported mips | front towers (mip ≤ 0): unchanged. Distant towers: the importer averages sRGB bytes, at mip 2 the front-lit edges keep 0.050 radiance per unit alpha instead of 0.092 → **fixed** |
| sunlight / skylight term | shader with one term only | the outline is in the **sunlight term**; the skylight alone has none |
| E's back map under S2's alpha | ratio per alpha | the back map's edges are bright (the silver lining), not dark |
| the bake itself | radiance per alpha near the silhouette, raw `.npy` | front map: 0.067 just inside the silhouette, 0.156 in the body (E: 0.052 / 0.113); side maps flat (0.083 / 0.065). The Cycles render shows the same lines between its own lobes (`rim-110-cause.jpg`, last panel) |

**Cause:** the front-lit map is dark at the limb. A near-opaque cloud seen
edge-on with the sun behind the viewer scatters little back from its
silhouette, and S2's dense skin (12.5 m mean free path, 2 px ramp; E has
5 px) turns that limb into a crisp line: the "outline on each lobe" of
`docs/cloud-detail.md`. Over a bright tower behind, it reads as an outline,
blue because the skylight takes over where the sunlight drops. Not a
compositing error: the bake renders the same lines where its own lobes
overlap.

## Fix: mipmaps in linear light

`tools/pack_six_way.py` writes `cloud7_pos.dds` / `cloud7_neg.dds`
(uncompressed RGBA8 sRGB, DX10 header) with their own mip chain, a box
average in linear light; level 0 is byte for byte the old PNG. Godot loads
DDS files as they are (no import step, the mips kept: checked against the
pack's levels). Same size and format, shader unchanged: screenshots only,
no bench.

Image diff (pixels with any difference / with a summed RGB change > 6):

| view | differ | > 6 | where |
|---|---|---|---|
| default | 2 387 | 35 568 | edges of distant towers, their shadows |
| 110 | 1 630 | 25 326 | |
| 200 | 2 140 | 45 224 | |
| 290 | 2 549 | 48 556 | |

(`magick compare -metric AE` with its default fuzz; the second column counts
pixels whose RGB sum moved by more than 6.) All changes sit on tower edges
and shadows (the occluders sample alpha at high mips, now box-filtered
from the same positions); the ground moves by a level or two through the
sky's reflection.

`far-edges-before-after.jpg`: 200 and 110 views at 4×, distant towers: the
edges and small fragments a little lighter. `towers-{110,290}-before-after.jpg`:
full frames (before left).

## Not changed: the outline itself

Physical for this bake; S2 was picked for its crisp lobes. Ways to soften
it, to decide on: a softer skin (S1, `--skin 2`, ~3 min bake), E's front
and side maps (5 px ramp; under S2's alpha they would be darker still), or
a limb lift in the pack (not physical).

**Correction (later the same day):** most of the outline was the six-map
skylight, not the sunlit limb: it showed most with the sun below the horizon
and behind the towers. Fixed by lighting the card with the sky-only render
(`../2026-10-21-baked-skylight`).
