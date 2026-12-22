# SunshineClouds3: a lighting cache instead of the sun march (design)

Step 4 of `docs/sky-todo.md` → "SunshineClouds3: improvements from Tailfin".
Design only, 2026-12-20: nothing here has been built or measured yet. Numbers
marked *est.* come from reading code, not from a bench.

## What Tailfin does (`src/atmosphere/clouds/cloud-volume.ts`, `cloud-window.ts`)

Two cascades, each made of three `Storage3DTexture`s: `field` (coarse
density), `light` (the sun and sky terms) and `diffuse` (1/4 resolution on
each axis, scattered light gathered from `light`).

| cascade | voxels | texel (h × v) | span | snap |
|---|---|---|---|---|
| near | 256 × 256 × 56 | 160 m × 76 m | 41 km | 16 texels = 2.56 km |
| far | 208 × 208 × 32 | 1200 m × 134 m | 250 km | 19.2 km |

- **Vertical:** from cloud base − 400 m to top + 280 m (3200–6800 m in the
  default preset, so 4280 m).
- **Format:** RGBA, with the three.js default type (8-bit unorm). The code
  does not set the type, and it stores the signed margin as `field + 0.5`,
  which fits 8-bit unorm. About 41 MB in all.
- **`field`:** the margin (noise minus threshold, + 0.5), height, the
  height fraction and the mean density.
- **`light`:** `exp(-0.104 τ_sun)`, sky visibility and ground visibility
  (4 taps above and 4 below), and the field's margin 52 m towards the sun.
  The view sample raises the first channel to the 6th power for the beam:
  storing a root of T keeps 8 bits usable in dark cloud.
- **Sun path:** starts 96 m from the voxel, first step 84 m, **18 steps,
  each 1.262× longer** (ends near 21 km). It marches through `field`, not
  the noise, and stops early at the grid's top or edge or when τ > 106.
- **Toroidal:** `cloud-window.ts` keeps every voxel at a fixed address with
  `fract(uv + wrap)` and a repeat sampler. The window follows camera + wind
  offset in *weather space*: in Tailfin, wind is a translation of the whole
  weather field, so wind only scrolls the window.
- **When it recomputes:**
  - `field`: only when the window snaps, and then only outside `keepField`
    (the strips that scrolled in).
  - `light`: those strips, plus a guard band and the sun path's reach.
    Any change of sun direction or σ relights the whole grid.
  - A shape change (coverage, base, top and so on) rebuilds both.
- **The short sun sample (correction to the to-do):** this is not a density
  march. `localLight` in `cloud-scattering.ts` takes the cached margin 52 m
  sunward (`light.a`), adds **one detail-noise lookup** at that point, and
  computes the optical depth as `(17·density + 79·filtered)·σ`.

So the to-do's numbers are right. Two things need correcting: the short
sample is one noise lookup on top of a cached margin, and the cache also
holds sky and ground visibility and a diffuse grid.

## Our grids

Our layer (`CloudLayer.gd`): 2000–7000 m, base noise 16.6 km over a 128³
texture (a **130 m** texel, isotropic), detail noise 1.8 km (14 m),
coverage noise 68 km, profile curve 64 entries (78 m). `max_distance`
150 km, flat planet, `cloud_scale` 1. Grid vertical range: 1900–7100 m
(5.2 km).

| grid | voxels | texel (h × v) | span | R16F, each |
|---|---|---|---|---|
| near | 256 × 256 × 64 | 160 m × 81 m | ±20.5 km | 8.4 MB |
| far | 256 × 256 × 32 | 1200 m × 162 m | ±154 km (covers `max_distance`) | 4.2 MB |

- **Near grid:** 160 m is about the base noise's own texel, so the coarse
  density keeps its shape.
- **Far grid:** it must be baked *prefiltered*, because point samples at
  1.2 km of 130 m noise alias into speckle. The 3D noise needs mips (a
  `textureLod` at mip about 3); check whether the vendored `.res` has them.
  If not, take 2×2×2 taps per voxel.
- **Near-to-far hand-over:** a cross-fade 14–19 km from the camera, as
  Tailfin does.

Per grid we store:

- **Density:** one channel, the coarse margin before the cut (signed, so
  R16F), from coverage, profile and base noise only. It has no detail, no
  curl and no wind beyond the base noise's.
- **Light:** two keys of **optical depth τ** (R16F). τ rather than T means
  trilinear filtering in optical depth. Step 3's exponents
  (`exp(-1.32 τ)`, `exp(-0.34 τ)`) and SunshineClouds3's `T^0.07` are then
  just `exp(-k τ)`.

**Memory:** near 3 × 8.4 + far 3 × 4.2 = **≈ 38 MB**. Sky and ground
visibility for steps 2 and 3 would make the light keys RG16F, about
+25 MB.

**Godot 4.8 RenderingDevice:** the addon already creates 3D storage textures
(the curl generator, the atmosphere LUTs) and keyed shadow maps.

- **Creation:** `RDTextureFormat` with `texture_type = TEXTURE_TYPE_3D`,
  `DATA_FORMAT_R16_SFLOAT` and `usage_bits = SAMPLING | STORAGE`. Check it
  once with `texture_is_format_supported_for_usage`: `r16f` storage is an
  extended format, which RADV has.
- **Binding:** `UNIFORM_TYPE_IMAGE` (`layout(r16f) image3D`) in the bakes,
  `UNIFORM_TYPE_SAMPLER_WITH_TEXTURE` with a linear clamp sampler in the
  raymarch.
- **Ownership:** `SunshineClouds3.gd` owns the textures, as it owns
  `shadow_texture`. It creates them lazily in `_render_callback`, frees them
  through `_retire` and `NOTIFICATION_PREDELETE`, and dispatches the bake
  once per engine frame (`first_viewport`) before the raymarch.
- **Shaders:** the bakes are new versions of `SunshineClouds3Raymarch.glsl`
  (`#ifdef CACHE_DENSITY`, `#ifdef CACHE_LIGHT`), so they share
  `sample_density`, as `SHADOW_MAP` does. The render graph puts the
  barriers between compute lists.

**No toroidal addressing.** Tailfin needs it because it rebuilds only on
change. We rebuild all the time anyway (see below), so each light key is a
full rebuild with its own origin and sun direction.

- **Origin:** snapped to a texel at build start, in the *base noise frame*
  (`p − layer.noise_offset`). Base wind and floating-origin shifts then
  cost nothing.
- **No seams:** nothing wraps.
- **Drift during a key's life:** about 1 s of base wind, 70 m against
  ±20 km.
- **Far teleport:** forces an immediate full rebake. That is a one-off
  hitch of about 1.5–3 ms *est.*; the alternative is the old march for one
  cycle.

## Relight over several frames

**Why it never stops.** Wind changes the coarse density every frame, not
just its position. With wind_scale 1 and the unnormalised direction (1,0,1)
(`SunshineClouds3Driver.gd`), the noises move at different speeds:

| noise | speed |
|---|---|
| base | 71 m/s |
| coverage | 141 m/s |
| detail | 18 m/s, rising 12.5 m/s |
| curl | 35 m/s (its strength is 0, so unused) |

So in the base frame, coverage drifts against base at about 70 m/s. The
cache keeps only what moves slowly at 160 m: coverage × profile × base
noise. The view sample keeps everything fine (detail, curl, and the exact
density at the sample itself).

**Scheme (recommended): one density grid, two light keys, build then fade**

1. **Build (K frames):** bake the new key's density in the first quarter of
   the frames, then its light in contiguous slabs. Meanwhile the displayed
   key is shown alone. A key under construction is never displayed, so its
   slab order can be chosen for coherence.
2. **Fade (F frames):** cross-fade `mix(τ_old, τ_new, w)` in the view
   sample: two fetches at the same address, no blend pass. Nothing is built
   during the fade, so the older key is free to overwrite next.

With K = F = 16, a cycle at 60 fps is 0.53 s, and the latency is about one
cycle. This is the pattern of the addon's shadow keys
(`cloud_shadow_update_interval`), sliced.

When the sun, the offsets and the settings are all unchanged, the cache can
stop rebuilding (T, or a still sun with no wind). **The bench then would not
see the update cost**, because time stands still during it. A setting
`lighting_cache_force_update` must keep it rebuilding for bench runs.

**How fast our sun moves.** Today it doesn't: `SunHours` changes by slider
or preset, as jumps ("Time runs" is still a to-do). A day of N minutes turns
the sun 6/N °/s: 0.25 °/s for a 24 min day, 3 °/s for a 2 min day. A shadow
lags the sun by about `path length × angle lag`:

| day length | lag at 0.8 s latency | shift, 2 km path | shift, 21 km path |
|---|---|---|---|
| 24 min | 0.2° | 7 m | 70 m |
| 10 min | 0.5° | 17 m | 180 m |
| 2 min | 2.4° | 84 m | 880 m |

The texel is 160 m, so the lag is invisible except at fast days with a long
path. A slider drag or a preset switch shows as a 0.5–1 s cross-fade.

**Alternative:** a single key relit in place, with no blend, at K about 8.
It needs a third less memory, but a jump shows as a quick slab wipe.

## In the raymarch

Per in-cloud sample, for the directional light, in place of
`light_transmittance`:

- **Fine part:** one sun sample over the first `s0` (about 60–100 m, the
  cache's start offset): `sample_density(p + L·s0/2)·s0`, without curl. This
  is today's code with one step. Later, Tailfin's cheaper form: the cached
  margin + one detail lookup.
- **Coarse part:** a trilinear `τ_cache(p)` from near, far or both blended
  (two keys each while fading), integrated from `s0` to the path's end.
- **Combined:** `T = exp(-(τ_fine + τ_cache))`.

What stays as it is:

- the `ms_volume` term (`ms_shape × T^0.07`, now `exp(-0.07 τ)`),
- the phases, `cloud_ambient`, and the atmosphere transmittance,
- the per-sample `light_transmittance`, kept for omni lights (we have none
  on the clouds) and as the fallback while no key is ready.

Effectors and heightmap lift are off in our setup; the bake ignores them at
first, and with them on the fallback is used.

**Shadows.** The `SHADOW_MAP` pass marches 32 density samples per texel
along the sun. From the cache it becomes one far-grid read of τ at the layer
floor, plus two at 1/3 and 2/3 of the layer for the screen-space shadows
inside it. The cloud-shadow map for the meadow (section 3, first item) can
be the same 2D read, published as a global. This won't save much: the whole
shadow pass costs 0.06 ms today (`cloud_shadows=false`: 5.280 vs 5.342). Its
value is the meadow shadows.

## Expected cost

Anchor: `light.shadow_samples` 4 → 2 saved 1.0 ms (5.342 → 4.338).
`_first_light_step` re-spreads the samples over the same 2 km: 4 steps of
113–1122 m become 635 + 1365 m. So the saving is about 0.5 ms per sample,
and the sun march is **about 2 ms of the 4.25 ms** *est.*; step 0 measures
it exactly.

| | today | with the cache (*est.*) |
|---|---|---|
| sun term per in-cloud sample | 4 `sample_density` (steps 113–1122 m) | 1 `sample_density` + 2–4 trilinear fetches |
| sun march (frame) | ≥ 2 ms | ~0.5 ms (fine sample) + ~0.1–0.2 ms (fetches) |
| cache update (frame) | – | ~0.05–0.15 ms |
| **saving** | | **≈ 1.1–1.4 ms** (frame 5.34 → about 4.0–4.2) |

**Where the update estimate comes from:** (4.2 M + 2.1 M voxels) / 32
frames is about 200 k voxels a frame. Each takes one coarse density eval
and 12–18 grid fetches. Today's march does about 4 × (in-cloud samples)
noise evals, on the order of 10 M a frame (*est.*), so the update is a few
percent of it.

**Compared with `shadow_samples=2`:** that alone saves 1.0 ms, but it
marches the same 2 km in two coarse steps (635 m, then 1365 m), which loses
the near-surface detail. The cache saves a little more, keeps a fine first
sample, and can afford a far longer path.

**Risks:**

- **Lag:** see above; only slider jumps show, as a fade.
- **Blur and leaks:** trilinear at 160 × 81 m blurs shadow edges. A voxel
  at a sunlit edge sees its own density, so the bake must start at `s0`,
  not 0. The fine sample restores the edge.
- **Precision:** none to fear with R16F τ (8-bit T would band in dark
  cloud).
- **Toroidal seams:** none, since nothing wraps.
- **Far grid aliasing:** it needs the prefiltered bake.
- **Bandwidth on the RX 6800:** the whole cache (38 MB) fits in the 128 MB
  Infinity Cache. Bake writes are under 1 MB a frame.
- **Interplay with step 1:** step 1's footprint LOD can drop the fine sun
  sample at distance and use the cache alone.

## Plan (each step benched as in the to-do)

Each step uses `--bench=5 --bench-quick --clouds=volumetric3`, frame
without grass, two runs before and after, and screenshots with
`--clouds=volumetric3`. A new `--volumetric3=lighting_cache=true/false`
switch gives A/B on the same build.

| step | what's done | check |
|---|---|---|
| 0 | **No code.** Bench `light.shadow_samples=0` and `=1` against 4. | The sun march's real cost, and one sample's cost (which is the fine sample's). Decides whether to go on. |
| 1 | Near density grid, baked whole each frame, unused. | Bake cost; screenshot identical pixel for pixel. |
| 2 | Near light grid from it: today's path (2 km, growth 2.15, from `s0`), whole grid each frame, unused. | Bake cost; identical image. |
| 3 | The raymarch uses it (fine sample + cache), old march beyond the near grid. | Frame cost (the main saving); screenshot diff explained (smooth vs jittered 4-step march); compare with a `shadow_samples=2` shot. |
| 4 | Far grid, prefiltered; fallback only for omni lights. | Cost; horizon screenshot; the user checks horizon flicker in motion. |
| 5 | Build-then-fade relight (K, F settings), `lighting_cache_force_update` for the bench. | Steady cost with forced update; the user drags the time slider and switches presets in motion. |
| 6 | Longer sun path (12–18 steps, ×1.26, up to 8–21 km). | Look change at low sun (evening preset): long shadows between towers, darker deck. |
| 7 | Shadow map from the cache; then the meadow's cloud-shadow global (its own to-do item). | Cost with `cloud_shadows` on; ground shadow screenshots. |
| 8 | Optional: Tailfin's cheap fine sample (margin + detail), RG keys with sky and ground visibility for steps 2/3, empty-space skipping with the density grid. | Each on its own. |

Each patch is marked "Meadow patch" and listed in `VENDOR.md` → "Our
changes". Tests: `dotnet build`; the smoke test's `teleports` step after
step 3 (full rebake on a far teleport) and `time` after step 5 (T freezes
the cache).

## Open questions

1. **Sun path length:** keep today's 2 km (today's look, step 3 compares
   cleanly), or go to Tailfin's ~21 km? The long path brings the long
   shadows between towers but changes the look, and it is the one that
   would make lag visible on fast days.
2. **Lag on jumps:** is a 0.5–1 s cross-fade after a preset or slider jump
   fine, or should a jump force a one-frame full rebake (about 1.5–3 ms
   once)?
3. **Day length:** what will "Time runs" use (minutes per day)? It sets K
   and F.
4. **Wind:** keep coverage at 2× the base speed (the cache copes by
   rebuilding), or give both one speed?
5. **Memory:** is ≈ 38 MB of VRAM fine (≈ 63 MB with sky and ground
   channels)?
6. **Cloud-shadow map:** in this step (step 7), or left to its own to-do
   item once the cache exists?

## Step 0 result (2026-12-20)

Measured after steps 1–3 (distance LOD, sky light, scattering orders),
`--bench=5 --bench-quick --clouds=volumetric3`, frame without grass, GPU
median, two runs each (noise ≤ 0.002 ms), no shader errors:

| `light.shadow_samples` | frame | vs 4 |
|---|---|---|
| 4 (default) | 3.509 | – |
| 2 | 3.160 | −0.349 |
| 1 | 2.989 | −0.520 |
| 0 (no sun march) | 2.774 | −0.735 |
| `--clouds=none` | 1.096 | |

The sun march costs **0.735 ms**, not the ~2 ms estimated above (the
1.0 ms anchor was measured before step 1's distance LOD cut the in-cloud
samples). The cache keeps the fine first sample (0.215 ms), so it can save
at most 0.52 ms, minus its own fetches and update (*est.* 0.1–0.25 ms):
**about 0.3–0.4 ms**. That is at the ~0.3 ms go/no-go threshold, and
`shadow_samples=2` already saves 0.35 ms without code (coarser march).
**Not built as a speed-up.** Reasons to still build it are the look: the
long sun path (step 6: long shadows between towers at low sun) and the
cloud-shadow map (step 7). The estimate table above is kept as written
and is superseded by these numbers.

## Prototype result (2026-12-21)

**Built (off by default):** `--volumetric3=light_cache=true` (Meadow patch
"light grid"). It is a single near grid, 256 × 256 × 64 R16F over ±20 km ×
the layers, baked whole each frame. It keeps today's 2 km path, with the
march's first full-detail step plus one trilinear fetch. Numbers, images
and the look comparison are in `docs/perf/2026-12-21-clouds3-light-grid/`.

- **Sun march now:** 0.456 ms (3 samples).
- **Bake:** 0.115 ms a frame when done whole.
- **Lookup:** saves only 0.067 ms, because the 3D fetch is expensive.
- **Branch while off:** +0.018 ms.
- **Net, rebaking every frame:** +0.048 ms. With amortisation it would be
  about −0.06 ms. `shadow_samples=2`: −0.15 ms.

**Look:** the grid can't be told from the march at noon, backlit or side
light. Wisp self-shadowing is kept by the fine first step. There are no grid
artifacts. `shadow_samples=2` washes out sunlit tops at noon.

**Conclusion:** not a speed-up at our sample counts. Its only remaining
value is the long sun path (step 6) and the shadow map (step 7). The grid is
in place to try those.

**Long sun path (2026-12-22):** step 6 is built, still off by default: up to
16 km at a low sun, a grid 82 km wide (320 m voxels), rebaked over 16 frames
into a second texture (no cross-fade needed), see
`docs/perf/2026-12-22-clouds3-long-sun-path/`.
