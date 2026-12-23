# Tailfin update: what is worth bringing in (2026-12-23)

Research only: read, nothing built or measured here. Costs are *est.* for the RX 6800.
Tailfin (https://github.com/felixpy/tailfin) compared from `000e280` (2026-12-16, the local
clone) to HEAD `c9e70a3` (2026-12-23). Paths are under `src/atmosphere/clouds/`, line
numbers at `c9e70a3`, which strips all comments: read `7d5bdb3` for the commented code.

## What changed

- **`7d5bdb3` (2026-12-20), the only real cloud update:** the bounced light (`cloudIndirect`),
  wind-driven shape changes, steadier history, calmer skipping of clear air, half the
  columns traced per frame above a megapixel.
- **`135860c` (2026-12-21, v0.1.0):** in the clouds only a cheap 3-tap reflection of the clouds
  for visors and other shiny surfaces.
- **Later commits to HEAD:** no cloud change, only comments removed.

`docs/clouds3-tailfin-comparison.md` (2026-12-21) already read `7d5bdb3` (it cites
`cloud-motion.ts`, which that commit added). So the bounced light is **not new since
then: we overlooked it**, dismissing the 3D cache as a speed-up only.

## Worth bringing in, in this order

| # | idea | benefit | cost *est.* | effort |
|---|---|---|---|---|
| 1 | Bounced light from a coarse grid | high: shaded parts lighter and less grey | 0.05–0.15 ms, grid included | medium |
| 2 | History that gives way where the cloud changed | medium: less smearing with fast morphing | ~0.01–0.03 ms | small |
| 3 | Reprojection that follows the shape changes | medium at fast morphing, else none | ~0.01 ms | small–medium |

### 1. Bounced light (`cloud-volume.ts:150`, `cloud-scattering.ts:240`, used at `cloud-raymarch-shader.ts:438`)

How it works:
- The light grid holds, per voxel, sun visibility as `exp(-0.104 τ)`, so it falls slowly with
  depth, plus how open the voxel is to the sky and to the ground (4 taps each).
- A second grid with 1/64 of the voxels averages 6 neighbours at two radii (1.55 and 4.6 fine
  voxels, about 250 and 740 m in the near grid). Sun light counts by `sqrt(visibility)` and
  only where the neighbour holds cloud. This is what brings light from a sunlit part into a
  shaded one.
- Each pixel reads it **once**, at the cloud's opacity-weighted distance, and adds sun, sky and
  ground light times the cloud's opacity. It is not read per march step, hence cheap.

It is an empirical fill, not a simulation: one bounce between neighbours, with weights set by eye.

For us (step B4 of `docs/clouds-indirect-light-todo.md`):
- Our `light_cache` grid (256 × 256 × 64, 320 m voxels, 82 km) stores only the sun's optical depth. The bake
  also needs the local density. Sky and ground openness can come later; our ambient has its own terms.
- Our voxels are twice as wide as Tailfin's near ones, so its radii in voxels would be 500 and 1500 m.
  Choose the radii in metres.
- The grid is off by default because it goes with the long sun path, whose dark undersides the user
  dislikes. **Bake it for the bounced light alone and keep the 2 km march for the direct light**; the two
  need separate switches. That can bring B4 before the decision on the long path.
- Its brightness factors don't carry over: Tailfin scales its phase functions differently. Tune with an F7
  strength, 0 = today's image.
- One read per pixel gives one value for the whole depth of the cloud, so fine relief gets none of it.
  If that looks flat, read it per march step instead (one more 3D fetch per step, dearer).
- The grid refreshes over 16 frames and the clouds now drift and morph faster: check that the light keeps up.
- The slow fall-off is the "gentler fade" of step B1. B1 stays the cheaper first try; B4 adds what it cannot,
  light from the side.

### 2. History that gives way (`cloud-resolve-shader.ts`, `reactive`)

Tailfin keeps up to 72 % less history where the cloud's distance changed **and** its opacity or
brightness changed too. It also gives nearly clear pixels little say in the reprojection distance, so gaps between
clouds don't pull it off. Ours clamps the history to the neighbourhood and drops it at surfaces and camera
cuts, but has no such test. Worth trying if fast drift and morphing smear at interlace 8; measure first.

### 3. Reprojection with the shape changes (`cloud-resolve-shader.ts`, `cloudDisplacement` with the frame's flow step)

Ours reprojects by the wind only and relies on the shape flow changing slowly (comment in
`sample_layer_density()`). With a morphing speed of 4 to 20 that is no longer certain. The flow is
linear in its uniforms, so the difference to the last frame can be added at one point per pixel.

## Not worth it

| idea | why |
|---|---|
| Wind-driven shape changes, octave warp, undulating base | have them |
| Three scattering orders, history agreement of four texels, less interlace while turning | have them |
| Blue-noise jitter | tried, no visible gain |
| Skip clear air with random first probes and step-back | speed only; already listed as "if needed" (sky-todo, item 10). Take the random first probe with it: it avoids bands |
| Half the columns per frame | ours traces 1 in 8 |
| Its whole two-grid light cache for speed | studied: 0.3–0.4 ms at best |
| Its darkening of very thin cloud (up to 25 % of the direct light) | mild "powder"; adds contrast, not whiteness |
| 3-tap cloud reflections | only for shiny things or water, which the meadow lacks |
| Storm, lightning, wing, sea and rain changes | flight simulator |

Nothing outside the clouds matters to a meadow game.

## Licence

MIT, (c) 2026 Felix Yang. Ideas need nothing; copied code needs its notice. Tailfin's
architecture notes say its light grid and scattering draw on Cloud Lab
(https://github.com/lovisdotio/cloud-lab, MIT, (c) 2026 Lovis Odin): copying those parts would call for that notice too.
Keep writing our own, and name both as sources in `docs/licences.md` when step 1 is built.
