# SunshineClouds3 vs Tailfin: techniques not taken yet (2026-12-21)

Research only, nothing built or measured. Tailfin read at `felixpy/tailfin`
HEAD (shallow clone, 2026-12-21), `src/atmosphere/clouds/`. Ours:
`addons/SunshineClouds3/Compute/SunshineClouds3Raymarch.glsl` (RM below),
`.../SunshineClouds3Resolve.glsl` (RS), defaults in
`scripts/VolumetricClouds3.cs` `OurDefaults` (full res, interlace 8,
400 steps, 3 sun samples; clouds ~2.54 ms on the RX 6800).
Already done or decided (not repeated here): distance LOD, sky ambient
(C#), scattering orders + glow, the lighting-cache study, sturdy history,
fixed-overhead fixes (`docs/sky-todo.md` → 3. Clouds, `VENDOR.md`).
All costs and savings are *est.* until benched per `CLAUDE.md`.

## Ranked shortlist

| # | technique | kind | benefit *est.* | effort / risk |
|---|---|---|---|---|
| 1 | Aerial perspective on the clouds toward our horizon colour (once per pixel at the cloud's centroid) | look | far deck melts into the horizon haze instead of cut-out contrast; ~0.01–0.02 ms | small (resolve only) / low |
| 2 | Blue-noise (void-and-cluster) ray jitter + golden-ratio temporal step, replacing PCG white noise | look + perf | less per-frame noise, history converges faster with interlace 8; could allow fewer steps; ~0 ms | small / low |
| 3 | In-cloud step grows with accumulated opacity, earlier exit (T < 0.02 instead of 0.005) | perf | 0.1–0.3 ms on thick decks; invisible (contributions behind 98 % opacity) | small / low |
| 4 | Skip the detail noise inside cores (only fetch it in the edge band) | perf | 0.05–0.15 ms (one 3D fetch fewer per core sample) | small / low (check cores don't go flat) |
| 5 | Motion-adaptive interlace (drop to 1–2 on fast turns, camera cuts, no history) | look in motion | no 8-frame smear when turning; costs ~+1–2 ms only during fast turns | medium / medium (frame-time spikes while turning) |

Next tier: long empty-air probes with backtrack (6), coarse-hit refine
by optical depth (7), octave domain-warp chain (8), undulating cloud base
and non-periodic weather modulation (9), low-sun height tint (10),
air-column shafts from the cloud-shadow map (11).

## Candidates

### 1. Aerial perspective toward the horizon (look)
- **Tailfin** `cloud-raymarch-shader.ts:440-488`: once per pixel, at the
  opacity-weighted cloud distance, it computes a per-channel extinction
  (Rayleigh-like `vec3(0.43,0.75,1.48)`, aerosol by altitude, plus an
  "into the limb" term smoothstep 18–102 km) and mixes the premultiplied
  cloud light toward sky inscatter (mid-sky colour near, horizon radiance
  far, a bit of sun glow `pow(cosθ,7)`), keeping premultiplication.
- **Ours** RS `composite()` ~383-425: with `atmosphere_enabled` false
  (`OurDefaults`), `aerial_perspective()` returns nothing, so a cloud 30 km
  away has the same contrast as one overhead. Godot's scene fog doesn't
  reach the compositor's clouds.
- **Port**: in the resolve, `t = exp(-k·rgb·d)`; `cloud = mix(horizon·α,
  cloud, t)` with the horizon/zenith colours from our sky gradient
  (`CloudSkyLight.cs` already samples it each frame; pass two colours).
- **Benefit**: the biggest look gap at the horizon; also hides far-deck
  aliasing that distance LOD left (`sky-todo` step 1 note). Cost ~0.01 ms.
- **Risk**: must match the sky shader's own haze so clouds don't glow
  against it; tune k per preset.

### 2. Blue-noise jitter, golden-ratio over time (look, enables perf)
- **Tailfin** `cloud-sampling.ts:9-100` builds a 64×64 void-and-cluster
  rank tile (4 decorrelated channels); `cloud-raymarch-shader.ts:186-197`
  `jitter = fract(rank + frame·0.618)`, remapped to 0.16–0.84 (no sample
  at the step's ends), a second channel for the skip phase, a third for the
  shafts. Balanced 8-sample sub-pixel sequence `cloud-sampling.ts:107-121`.
- **Ours** RM:509 `pcg3d(pixel, frame)` white noise for the view and sun
  jitter; the interlace order is a fixed pattern (RM ~460-470).
- **Benefit**: white noise is what the temporal filter has to average;
  blue noise + low-discrepancy time sequence converges in fewer frames, which
  matters most at interlace 8 (each pixel only re-traced every 8th frame).
  Should cut the horizon/edge shimmer measured in
  `docs/perf/2026-12-20-clouds3-frame-reuse/`. Might then allow a lower
  `max_steps` or larger `step_footprints` at equal noise (perf).
- **Effort**: a 64×64 RGBA8 texture (generate offline or in C#), one fetch.

### 3. Opacity-driven step growth and earlier exit (perf)
- **Tailfin** `cloud-raymarch-shader.ts:354-366`: `curStep = fineStep ·
  min(2.85, 1 + max(0.92·(1−T), 0.62·emptyRun))` — steps lengthen as the
  ray gets opaque (and after empty samples); loop exits at T < 0.019 (:346);
  only 132 iterations (`atmosphere-uniforms.ts:25`).
- **Ours** RM:585-592 fixed `cloud_step` inside cloud whatever the
  opacity; exit at opacity > 0.995 (RM:673-676), 400 steps.
- **Benefit**: the last 1.5 % of opacity costs many steps in thick
  cumulus; growing the step with (1−T) about halves the samples after the
  front surface. *est.* 0.1–0.3 ms; the image change is in the 2 % behind
  the front, under the noise. Exit threshold alone is a one-line A/B.
- **Risk**: the skipped tail also hides a back-lit rim's contribution;
  check backlit evening views.

### 4. Detail noise only in the edge band (perf)
- **Tailfin** `cloud-scattering.ts:137` fetches the fine octaves only while
  `-0.092 < humidity < 0.275` (near the visible contour) and the finest
  (:146) only at `lod < 11`.
- **Ours** RM:194-204 already skips the detail where the base can't reach
  the threshold (outside), but inside a core it is fetched whenever
  `detail_amount != 0` (any `detail_power` < 1).
- **Port**: also skip when `shape − detail_reach_norm > edge` (the detail
  can't bring the sample near the cut), using a constant density there.
- **Benefit** *est.* 0.05–0.15 ms (one of two 3D fetches on core samples).
  **Risk**: cores lose internal variation visible as lighting texture;
  compare screenshots at noon.

### 5. Motion-adaptive interlace (look in motion)
- **Tailfin** `cloud-sampling.ts:133-145` interleaves only when history is
  valid and `uMotionFactor < 0.12`, not in fog or lightning; otherwise
  every ray every frame.
- **Ours** interlace 8 always; camera cuts drop history (sturdy history)
  but fast turns keep the 1-in-8 refresh.
- **Port**: in `SunshineClouds3.gd`, pick interlace from the camera's
  angular speed (8 still / 2 turning), with hysteresis.
- **Benefit**: crisp clouds during mouse turns; cost only while turning
  (interlace 2 = 4.56 ms, `clouds3-full-res` notes) — a frame-time spike
  the user may dislike; a middle step (4 → 3.39 ms) is safer.

### 6. Long empty-air probes with backtrack (perf)
- **Tailfin** `cloud-raymarch-shader.ts:374-397`: where the cached coarse
  field says clear (`field.r < 0.329`), jump `reach` = 0.056·t (405–1860 m),
  randomly phased; on landing in dense cloud after a long jump it steps back
  0.8× and resumes finely.
- **Ours** RM:585 coarse step grows with distance (Nubis) but each empty
  step runs `sample_density`, which exits early only on zero profile ×
  coverage (RM:172-175), i.e. it reads profile + coverage + base 3D noise.
- **Port**: where `coverage` (2D) is 0 (or below a margin), stride by a
  larger factor; backtrack as Tailfin. *est.* 0.05–0.2 ms at partial
  cover, ~0 at overcast. Needs care: our coverage map is the only cheap
  field we have (no 3D cache), so the probe is coarser than Tailfin's.

### 7. Coarse-hit refine by optical depth (perf)
- **Tailfin** :413 re-marches a long step only if `τ > 0.121` there.
- **Ours** RM:600-607 always re-marches when a coarse step finds any
  density. Thin wisps found with a coarse step could keep it. Small
  saving, small risk of wisp aliasing.

### 8. Octave domain-warp chain (look)
- **Tailfin** `cloud-scattering.ts:119-151`: each octave's `gba` warps
  the next (large → plume → fine → spray), octaves rotated against each
  other, with separate slow erosion vs. shape rates (`cloud-motion.ts:11-12`).
- **Ours** RM:179-204 one curl warp (applied before the base) and one
  detail octave of the same noise texture. Adding the warp of the detail
  lookup by the base noise's other channels (if our texture had them)
  gives billowy, less "noise-textured" edges. Effort medium (noise texture
  channels), cost one extra fetch where detail is read.

### 9. Undulating base and non-periodic weather (look)
- **Tailfin** `cloud-density-shader.ts:60-75` multiplies coverage by two
  incommensurate sines (breaks texture repeat); :100-113 raises/lowers
  the cloud base by ±320 m per cell.
- **Ours** flat `cloud_floor` per layer, coverage texture tiles. A base
  offset from the coverage noise is cheap (ALU) and removes the "glass
  floor" look of the deck from below at evening.

### 10. Low-sun height tint (look)
- **Tailfin** `cloud-scattering.ts:227-232`: below ~10° sun, direct
  light tinted from orange at the base to warm-white at the top by height.
  We feed our sun's colour (C#) but its colour is uniform through the
  cloud; a base-to-top tint gives the redder undersides of real sunsets.
  ALU only; the earlier "height colour" trial was for the ambient, not this.

### 11. Air-column shafts from the cloud shadow (look)
- **Tailfin** `cloud-shafts.ts:43-95`: 3–7 taps along the air in front of
  the cloud, each reading the cached sun visibility, adds Mie-phased
  inscatter (volumetric crepuscular rays, also beside the sun).
- **Ours** screen-space `SunShafts.cs` only toward an on-screen low sun.
  Our cloud shadow map (`CloudShadows.cs`) could feed the same taps in
  the resolve. *est.* 0.1–0.2 ms; medium effort; overlaps SunShafts.

### Considered, not recommended
- **Lighting/density 3D cache** (`cloud-volume.ts`, `cloud-window.ts`):
  already studied, `docs/clouds3-lighting-cache.md` (≤ 0.3–0.4 ms).
- **LOD-widened edge smoothstep** (`cloud-scattering.ts:157`): tried in
  distance LOD, filled gaps between far clouds; dropped.
- **Tailfin's extinction** `exp(-1.32τ)/exp(-0.34τ)`: tried, too dark.
- **Paraboloid earth curvature** (`cloud-raymarch-shader.ts:58`): ours
  has a spherical planet option already.
- **Depth feather** (:332, :400): soft cloud/geometry intersection;
  our clouds don't touch the meadow geometry.
- IMC/storm, lightning, aircraft mask: flight-sim specific.

## What we do better than Tailfin
- Per-sample sun march (3 samples) through the actual detail, with omni
  lights and effectors; Tailfin's sun light comes from a coarse grid plus one
  52 m tap, and relights the whole grid on any sun change (we follow the
  time of day continuously at no relight cost).
- Multiple stacked layers with per-layer profiles; Tailfin has one slab.
- Sturdy history plus origin-shift-aware reprojection and skip-when-idle.
- A separate cloud-shadow map feeding the grass/terrain lighting.
