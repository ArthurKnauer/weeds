# Postponed: indirect light in the clouds

Postponed by the user on 2026-12-22; steps 1 and 4 done on 2026-12-23. The clouds' long sun path
(`light_cache`, f8f19bb) stays off by default until this is done.

## Why

With the long sun path, clouds shade each other over up to 16 km, and their
undersides at a low sun turn nearly black. The user: "very bad, way too dark on
the underside, it looked much better before"
(`docs/perf/2026-12-22-clouds3-long-sun-path/`, `low-side-*.png`).

- The 2 km march lets sun leak into places it shouldn't reach. That stood in
  for light real clouds do get; the long path removes it and adds nothing.
- The bounced light follows the direct sun's path, so it goes when that does.
- Near sunset the clouds are also up to ~3.2x too dark against the sky, as they
  ignore the camera exposure. Being fixed separately on 2026-12-22; look at the
  long path again after that, before starting here.

The `-truth.png` images there are a reference for the sun's path only. They use
the game's own simplified scattering, so they don't show how a real cloud looks.

## What we have

`addons/SunshineClouds3/Compute/SunshineClouds3Raymarch.glsl`:

- **Direct sun:** transmittance along the path to the sun.
- **Bounced sun** (`upstream_ms`, `sun_scattering`): softer copies of the direct
  light. The second order is transmittance ^ `multiple_scattering_depth_power`
  (0.07), the third exp(-0.17 tau) towards the tops, plus `backlit_glow`. All use
  the optical depth towards the sun, so they vanish over a long, dense path.
- **Sky and ground** (`cloud_ambient`): from the height in the layer and the
  local density (Hillaire 2016), `ambient_occlusion` 0.75.
- **Missing:** light arriving from the side, from a sunlit part into a shaded
  one or from cloud to cloud.

## Techniques

| Technique | Fit |
|---|---|
| Gentler fade: bounced light falls roughly as 1/depth in thick cloud (diffusion), not exponentially | Very good: small shader change, expected to be almost free; no sideways light |
| Spread light through the light grid, bright cells to their neighbours | Best match: the grid exists and bakes over 16 frames; needs the grid on, cost to be measured |
| Several wide cones per sample | Works, expensive per pixel |
| Neural or precomputed light | Can look excellent, poor fit for clouds that change shape |
| Path tracing | Far too slow for the game; good as an offline reference |
| SDFGI, voxel GI, screen-space GI | Made for surfaces, not clouds kilometres across |

Fit and cost here were estimates from before steps 1 and 4 were built.

## Steps

Steps 3 and 4 go on in `docs/clouds-realism-todo.md` (2026-12-23): the built grid looks much like a tone curve and stays
off until the reference exists.

1. [x] **Gentler fade:** part of step 4, not a step of its own. The bounced light there fades as
   1 / (1 + 0.11 tau). In the march it would follow the sun's path only, and lift the same shaded parts twice.
2. [ ] **F7 strength for the long shadows**, to blend between the 2 km march and
   the long path.
3. [ ] **Path-traced reference:** a few offline stills with all the bounces, for
   the same cloud, sun and camera; tune steps 1 and 4 against them.
4. [x] **Sideways light through the grid** (2026-12-23), spread over the bake's frames: F7 "bounced light in the
   clouds", `--cloud-bounced-light=`, 0 (off) by default until **the user picks the strength**. 0.07 ms; no pops on a
   running day or in fast drift. `docs/perf/2026-12-23-cloud-bounced-light/`
   Tailfin does this with a coarse second grid read once per pixel; how it works and how it
   would fit our grid without the long sun path: `docs/tailfin-update-2026-12-23.md`, item 1.
5. [ ] **Comparison for the user:** 2 km march, long path, and long path with
   the fill light, at low-sun poses and noon. The long path becomes the default
   only if the user prefers it.

Done when shaded undersides at a low sun read as a muted blue-grey or mauve,
darker than the lit parts but not black, and the user has picked the default.
