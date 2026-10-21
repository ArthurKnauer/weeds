# Alligator detail in the volumetric clouds (2026-10-21)

A first real-time try of the offline cauliflower trick (`docs/cloud-detail.md`)
in SunshineClouds2. Cost ignored for now: the point is what the look can get to.

## What changed

- `tools/cloud_alligator_texture.py`: bakes `cloud_noise.alligator` (now
  tileable, `period`) into `assets/clouds/alligator_noise.png`, a 128³ 3D
  texture (PNG of 16 × 8 slices), 8 cells per tile, four seeds in RGBA.
- Addon patch (`SunshineClouds.gd`, `CloudsInc.comp`,
  `SunshineCloudsCompute.glsl`), off by default (`alligator_detail`):
  1. The coarse shape (large × medium noise, the plugin's own) unclamped:
     0..1 inside, below 0 outside.
  2. Turned into a signed distance in metres: value over its gradient
     (finite differences, `alligator_gradient_step` 200 m apart).
  3. The surface moved by the alligator octaves, `relief` × (noise − mean),
     inward shifts × `inward` (the offline E settings by default: 2 km puffs,
     5 octaves, gain 0.55, roundness 0.5, relief 1200 m, inward 0.5).
  4. Cut off over `alligator_edge` 40 m; inside, the coarse density, at least
     `alligator_fill` 0.3. Replaces the small noise's erosion.
- F7 → Sky → "Volumetric clouds: cauliflower detail"; `-- --volumetric=prop=value,…`
  sets any volumetric setting at startup; `tools/cloud_volumetric_compare.sh`
  makes labelled grids of settings from it.

## Checks

- Detail off: identical to the old code (`volumetric-before/after.png`,
  plugin defaults, pitch 10°: 0 pixels differ; `default-before/after.png`,
  default view, photo clouds: 0 pixels).
- Unit tests 112 passed. Grass bench 0.554 ms, budget OK, no shader errors.
- Python: `test_alligator_tiles_with_period` (the texture wraps).

## What the sweeps showed (coverage 0.7, pitch 10°)

- **A depth guess doesn't work** (`sweep1-clamped-profile.jpg`): a fixed
  "metres per unit of coarse shape" barely changed the shape, and outside the
  clamped shape there was no distance at all, so small values sprouted puffs
  all over the sky. The coarse field's steepness varies too much; the
  gradient-based distance fixed both.
- **With the gradient distance the displacement works**
  (`sweep2-gradient-distance.jpg`, `edge-zoom-off-on-c4k-c8k.jpg`: off, E,
  4 km cells / 2400 m relief, 8 km / 4800 m): the silhouettes get lobes,
  4 km cells read best at this cloud size (the default layer is 1.5–25 km
  high, much bigger clouds than our tower). Large relief grows new small
  clouds in clear sky where the coarse field almost reaches the surface.
- **The lobes show in the outline, not in the shading**: the underside stays a
  flat grey. Self-shadowing between lobes needs light samples finer than the
  lobes; the plugin's light march is coarse.
- **The far clouds get noisier, not puffier**: a 40 m edge sampled with
  400–500 m steps aliases. A 200 m edge is calmer but softer.
- **Finer steps** (`sweep3-fine-steps.jpg`: 100–150 m, 1000 steps) resolve
  more: the edges are crisper, but the small detached puffs become visible
  everywhere (flat white smears). More light steps change little at this
  distance.
- **A low cumulus layer** (`sweep4-low-layer.jpg`: 1.2–4 km, 40 km clouds):
  the plugin's soft clouds get denser and darker with the detail (fill 0.3
  everywhere inside), not yet cauliflower.

Cost (bench-quick, coverage 0.7, cells 4 km): clouds 3.2 ms without the
detail, 14.3 ms with it (frame 4.79 → 15.86 ms, no clouds 1.55 ms): three
extra coarse samples for the gradient plus five octave fetches per sample, in
the light march too.

## Next

- Step 3 of the plan, finer steps near the surface only, so the detail is
  resolved without marching the whole sky at 100 m.
- Light: lobes need self-shadowing to read from below and in side light.
- Limit growth into clear sky (an outward cap or a smaller outward relief).
- Cheaper gradient later: central differences once per step, or a baked
  distance field of the coarse shape.
