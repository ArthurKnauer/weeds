# SunshineClouds3: sun light from a coarse grid (Tailfin) vs the sun march, 2026-12-21

RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from f7b4bc9. Prototype, off by
default: `--volumetric3=light_cache=true` (SunshineClouds3.gd `light_cache`,
Meadow patch "light grid").

## What was built

- A world-aligned 3D grid around the camera, **256 x 256 x 64 R16F
  (8.4 MB)**, 40.96 km wide (160 m voxels) x the layers' 5 km (78 m),
  snapped to voxels. It stores the **optical depth** towards the sun.
- **Bake:** a compute pass (`light_cache` version of
  `SunshineClouds3Raymarch.glsl`, 4x4x4 groups) marches each voxel through
  `sample_density` like the view's sun march past its first step: the same
  2 km path and growth, at midpoints, with the voxel width as the footprint,
  so the detail noise fades out (Tailfin's coarse field). The whole grid is
  rebaked **every frame** here; `light_cache_update_interval` = N rebakes
  every N frames (0 = once).
- **View sample:** inside the grid, the march's own first step stays
  full-detail and jittered. The rest is one trilinear fetch:
  `T = exp(-(τ_first + τ_grid))`. Outside the grid (> 20 km), with the
  heightmap on, or with fewer than 2 sun samples, the march is used.
- The **path length was kept** (2 km, our 3 samples), so the grid compares
  like for like with the march. Tailfin's long 21 km path, which brings the
  long shadows at low sun, was not tried.

## Cost (`--bench=5 --bench-quick --clouds=on`, frame without grass, GPU median ms, two runs)

| variant | frame | vs march |
|---|---|---|
| march (default, before the patch) | 2.978 / 2.966 | – |
| march (default, with the patch, grid off) | 2.987 / 2.993 | +0.018 |
| **grid, rebaked every frame** | 3.035 / 3.041 | **+0.048** |
| grid, baked once (lookup alone) | 2.922 / 2.925 | −0.067 |
| `light.shadow_samples=2` | 2.839 / 2.840 | −0.150 |
| `shadow_samples=1` (reference) | 2.702 / 2.698 | −0.290 |
| `shadow_samples=0` (no sun march) | 2.537 / 2.531 | −0.456 |
| `--clouds=none` | 1.095 | |

Noise ≤ 0.012 ms. Grass 0.496–0.501 ms in all runs (budget 0.53, OK), no
shader errors.

What these numbers mean:

- **The sun march costs 0.456 ms** now (0.735 at step 0; the adaptive step
  cut the in-cloud samples). Its first full-detail sample is 0.165 ms.
- **The full bake costs ~0.115 ms a frame** (every frame minus once). An
  amortised bake (over 16–32 frames, as designed) would cost < 0.01 ms.
- **The lookup saves only 0.067 ms.** It replaces 2 of the 3 noise samples
  with one trilinear fetch, but the fetch from an 8.4 MB 3D texture is far
  from free: grid-once minus `samples=1` is ~0.22 ms.
- **The cost of keeping the patch, switched off, is +0.018 ms.** The branch
  in the light loop costs registers. A build with the grid behind a define
  would remove this.

Best case with amortisation: about −0.06 ms. That is well below
`shadow_samples=2` (−0.15 ms, no code).

## Images (`<pose>-march.png` / `-grid.png` / `-samples2.png`)

- `noon`: `--sun=12,6,52 --pitch=15`.
- `backlit`: `--sun=19.5,6,52`, the default view into a 5.5° sun.
- `side`: `--sun=19.5,6,52 --yaw=145 --pitch=8`, a low sun from the right.

Same-build repeats match pixel for pixel, and so do the grid-off patch and
the unchanged code (noon: 0 px).

`magick compare` against march (of 1.44 M px):

| pose | grid, AE at 1 % fuzz / MAE | samples2, AE at 1 % fuzz / MAE |
|---|---|---|
| noon | 2445 / 0.29 % | 14947 / 1.18 % |
| backlit | 2695 / 0.28 % | 2554 / 0.38 % |
| side | 2195 / 0.22 % | 3153 / 0.30 % |

**How they look** (1:1 crops side by side):

- **Grid vs march:** these are hard to tell apart in every pose.
  - The self-shadowing on wisps and puffs is kept, because the full-detail
    first step carries the edge shading.
  - The grid is a shade smoother and lighter in a few deep folds: its
    160 m voxels lose the darkening that sub-voxel structure gives past the
    first step.
  - There is no blockiness and no visible grid, seams, banding or leaks.
  - Low-sun shadows are unchanged, as expected: the path is the same 2 km.
- **samples2 vs march:**
  - **At noon it is visibly worse.** The sunlit tops of the big cloud wash
    out to flat white, the folds lose their shading, and there is more grain
    (2 coarse jittered steps).
  - At low sun (backlit, side) it is close to the march.
- **Neither gives the "better looking clouds" the question hoped for.** The
  long shadows Tailfin gets at low sun come from its **21 km path**, not
  from the grid as such. The grid only makes such a path affordable: a long
  march per view sample would cost several times the 0.46 ms.

## Verdict

- **As a speed-up:** not worth it. It saves 0.07 ms at best (lookup only)
  and costs +0.05 ms with the per-frame bake. Amortised, it would come to
  about −0.06 ms, plus 0.018 ms for the off path.
- **On look:** the grid equals the march. It is clearly better than
  `shadow_samples=2` at noon.
- **What it could still bring:** the long sun path (design step 6) and the
  cloud-shadow map from the grid (step 7), since the grid's cost depends on
  voxels, not on path length. **Next experiment if wanted:** bake 12–18
  steps over ~10–20 km and compare the low-sun poses.

`noon-crop-march-grid-samples2.jpg`: 400×300 crops at 1:1, left to right march, grid, samples2.
