# Grass culling

How the GPU-driven grass decides which blades to draw each frame, the tools
for looking at it, and what was measured. The flower cards still draw per
chunk and are not covered here.

## The pipeline

### 1. Chunks, on the CPU (`GrassField.cs`)

The field is a grid of 12 m chunks (`ChunkSize`) out to `MaxDistance`
(180 m). Every chunk uses the same low-discrepancy layout of blade points
(`GrassInstances`), sorted by rank, so the first *n* points are an even
thinning of the whole chunk.

- **Streaming** (`UpdateChunks`): when the player has moved `UpdateDistance`
  (2 m), chunks are added and removed around them. Each chunk gets an LOD
  level (`SelectLod`, from `GrassLod.PlanLods` with `LodStep`) by its nearest
  distance minus the update distance, so it submits enough blades for the
  densest point it may reach before the next update. Within
  `ShadowCastingDistance` (plus the update distance) a chunk is marked as
  casting shadows; the default scene sets this to 0, so grass casts none.
- **Per frame** (`SubmitGpuFrame`): a chunk whose bounds miss the camera's
  view (`GrassGpuCulling.Intersects` against the frustum planes) is skipped,
  unless it casts shadows. The rest go to `GrassGpuField.Submit` near to far,
  each with its transform, world cell, blade count and shadow flag. The
  totals per draw class grow the instance buffers (`EnsureCapacity`).

### 2. Per blade, on the GPU (`shaders/grass_cull.glsl.gdshaderinc`)

The submitted blades are cut into batches of 256 (one workgroup each).
Three compute passes run on the render thread before the frame draws:

**Pass 1, classify.** For each blade (`classify()`):

1. **Position:** the layout point turned and moved by its chunk, plus the
   scatter jitter (`blade_at`), and its distance from `player_position`.
2. **Thinning** (`grass_blade_lod`): the blade's rank against the density
   wanted at its distance (`density_fraction`, `lod_keep`). Blades past the
   density at their distance are dropped; the ones at the edge shrink or
   dither out, so the thinning has no visible step.
3. **View test:** a sphere around the whole plant against the six frustum
   planes. Its centre is the root (on the fetched terrain height), its
   radius the blade's own height plus half its width
   (`grass_blade_reach`): the bend keeps the stem's length, so no point
   of the blade gets further from the root. The height is worked out from
   the canopy height noise (one texture fetch), the blade's random and the
   tallest tuft; the tuft's Voronoi search is left to pass 3. Until
   2026-10-19 every blade was bounded as the tallest plant, with the
   sphere at half its height and the height counted about 1.5 times
   (`docs/perf/2026-10-19-tight-cull-bounds`).
4. **Shadow casters:** a caster that fails the view test gets a second sphere
   stretched toward the shadow side (`-sun`, up to `max_shadow_length`
   20 m), so a blade just outside the view still casts its shadow into it.
5. **Class:** the blade's segment tier by its own distance (`SegmentTiers`:
   `TierSegments` 5, 2 with `TierEnds` 25 m; up to 8 tiers, optionally
   scaled by the blade's height), each with or without shadows: two classes
   and two draws per tier (`GrassGpuField.Classes`).

Each blade's result goes to the `classes` buffer, and each batch counts its
classes.

**Pass 2, offsets.** One workgroup scans the batch counts into each batch's
first index per class, and writes the totals into the classes' indirect draw
commands (capped at buffer capacity).

**Pass 3, write.** Each batch packs its survivors into its first lanes, so
the heavy work fills whole waves. Each survivor is worked out once
(`grass_blade`: height, bend, colours...), packed into 5 vec4
(`grass_blade_pack`) and written at its index in blade order. The result is
the same every frame and keeps the chunks' near-to-far order.

### 3. Draw

Four indirect MultiMeshes (one per class), drawn by `grass.gdshader`, which
only unpacks and bends. Shadow passes draw only the two casting classes.

### Costs and why the test is per blade

All three compute passes cost about 0.073 ms (RX 6800, default spawn),
mostly pass 3. The view test is 6 dot products on values pass 1 needs
anyway for the thinning (position, distance, terrain height), so testing
per tuft or per cell would save little. It would also need the blades sorted
by place within each chunk, which works against the rank order the thinning
relies on. Tufts are not stored at all: each blade finds its tuft (a Voronoi
cell) while it is worked out.

A plant-shaped box instead of the sphere costs the same to test and would
reject the blades in a band about 1 m wide outside the screen edges. Those
are drawn but clipped right after their vertices are shaded, so they cost
vertex work and no pixels. Estimated: a few percent of the drawn blades,
about 0.01 ms; not measured.

## Terrain occlusion: measured, not built

The view test does not know about hills. From a valley or a slope, the grass
behind the next crest is drawn and then lost in the depth test.

### The probe (`--occlusion-probe`)

A measurement-only flag. Pass 1 then marches each drawn blade's line of
sight to the eye in 1 m steps over the terrain mesh's heights, and counts
the blade if the terrain hides the top of the tallest plant that could
stand there (`ground + max_plant_height + 0.1`). Shadow casters are left
out: a hidden caster's shadow can still fall into view. This is the exact
answer, so it bounds what any terrain test can cull.

- `--occlusion-probe`: counts only. The count is printed every 30 frames
  (`occlusion probe: ...`) and in the bench output.
- `--occlusion-probe=cull`: also drops the hidden blades, to bench the
  saving.
- The march is compiled in only with the flag (`OCCLUSION_PROBE`,
  `OCCLUSION_PROBE_CULL`). It adds 0.06–0.11 ms of compute, so compare only
  the draw part (grass − compute) and the compute difference.

### Results (2026-10-19, `docs/perf/2026-10-19-occlusion-probe`)

Poses were ranked on the CPU (`estimate_poses.py`, a port of
`WorldNoise.Height`, 400 random poses) and counted on the GPU. About 145 k
blades are drawn at each:

| pose | hidden | grass (count) | grass (cull) | saved |
|---|---|---|---|---|
| default spawn (bench pose) | 0 % | ~0.68 ms | | 0 |
| median random pose | 4 % | | | ~0.015 ms (estimated) |
| 75th percentile | 21 % | 0.805 ms | 0.727 ms | 0.078 ms |
| looking up at a crest | 45 % | 0.882 ms | 0.729 ms | 0.155 ms |

Saved includes the smaller pass 3. About 2.5 µs per 1000 hidden blades
(mostly far, 2-segment ones). Screenshots with and without culling are
identical pixel for pixel. So: little on average, but the hilly views are
the expensive ones, and culling would bring them back to ~0.73 ms.

### Terrain only: a horizon test (superseded)

Superseded by the HZB culling (below, on by default): last frame's depth
already holds the terrain, so the HZB culls everything the horizon test
would, apart from the one-frame holes after fast turns, teleports and
origin shifts, which haven't shown. Left here as the terrain half of
"Exact occluder depth for this frame" (`docs/todo.md`, Culling), the
alternative if the HZB ever shows holes.

The plan: a small pass 0 marches the terrain outward from the camera, one
thread per azimuth column (e.g. 2048), and stores the highest elevation
slope so far per distance ring. Pass 1 then hides a blade whose top's slope
is below the horizon at its column and ring, conservatively (neighbouring
columns, a margin). It is exact for this frame, unlike Hi-Z culling from the
last frame's depth, which can leave holes after fast turns, teleports and
origin shifts. Worth it only if pass 0 costs well under ~0.03 ms.

From the former todo entry:

- **Details:** The terrain is our
  only large occluder, and it is a height field, so its occlusion can be
  computed exactly for this frame, before culling. A small pass 0 before
  pass 1: one thread per azimuth column around the camera (e.g. 2048
  columns, or only those within the horizontal field of view plus a
  margin). Each thread marches outward over `world_sample(xz).height`
  (steps growing with distance, e.g. 0.5 m near and 4 m at 180 m; the
  baked heights inside `world_data`, analytic outside) and writes, per
  distance ring, the largest elevation slope so far,
  `(height - eye_y) / d`, into a small image (columns × rings, R16F or
  R32F). In `classify()`, a blade is hidden when the slope of its highest
  point, `(ground + max_plant_height - eye_y) / dist`, is below the
  horizon slope at its column and at the ring just before
  `dist - max_reach`. Stay conservative: take the maximum of the
  neighbouring columns the plant's radius covers, and subtract a small
  margin. Shadow casters skip the test: they all stand within
  `shadow_fade_end` of the player (`grass_casts_shadow`), where hardly
  anything hides them, and a hidden caster's shadow can still fall into
  view.
- **Flower cards too:** they still draw per chunk. A chunk-level version
  on the CPU (the same horizon over chunk corners) could hide whole card
  chunks; `WorldNoise.cs` mirrors the height.
- **Cost:** 2048 columns × ~150 steps ≈ 300 k height lookups per frame
  in one dispatch, plus one image fetch per blade in pass 1. Bench it
  with the perf rule and compare the screenshots: identical, unless the
  test hides something visible (then the margin is too small).

## Occlusion culling (HZB): on by default (O)

**How it works** (`HzbEffect.cs`, `behind_hzb` in pass 1):

- A compositor effect after the transparent pass reduces the depth buffer to a
  farthest-depth pyramid (`shaders/hzb_reduce.glsl`, 5 levels per dispatch
  through shared memory: 0.015 ms at 1080p). It keeps that frame's view and
  projection with it.
- In the next frame, pass 1 projects each blade's sphere (the tight bound
  from step 3 above) with that old camera, origin shift applied. It takes
  the sphere's exact outline on screen and reads the finest pyramid level
  where that covers at most 4 × 4 texels. The blade is culled if its
  nearest point is behind the farthest depth there.
- The depth holds the terrain, the boulders and the grass itself (its depth
  prepass), so grass hides grass too. Shadow casters are never culled.
- It only uses a pyramid built since it was switched on (none on the first
  frame). With the culling
  frozen (H) it tints hidden blades red instead of culling them.

**Controls:**

| control | what it does |
|---|---|
| O / `--no-occlusion` | switches it off / starts with it off |
| `--hzb-probe` | only counts what it would cull |
| Shift+H | shows the pyramid (`HzbOverlay`) |
| Ctrl+H (`--cull-radii`) | draws every blade as a line as tall as its culling radius |
| `tools/hzb_rock.sh` | starts at a large rock |

**Measured** (2026-10-19, `docs/perf/2026-10-19-hzb-probe`). Grass cost in
ms, off → on:

| pose | hidden | MSAA 2× (default) | no MSAA |
|---|---|---|---|
| spawn | 18 % | 0.656 → 0.746 (+0.090) | 0.381 → 0.378 (±0) |
| median | 41 % | 0.744 → 0.767 (+0.023) | 0.420 → 0.400 (−0.020) |
| 75th percentile | 37 % | 0.711 → 0.734 (+0.023) | 0.444 → 0.375 (−0.069) |
| crest | 59 % | 0.828 → 0.802 (−0.026) | 0.461 → 0.350 (−0.111) |
| large rock (`--preset=large-rocks`) | 86 % | 0.513 → 0.303 (−0.210) | 0.438 → 0.137 (−0.301) |

"Hidden" is the share of the blades that pass the view test (from the
blades drawn, off → on).

The MSAA column above still has the extra depth resolves of the first
version (effect after the opaque pass). After the transparent pass
(`docs/perf/2026-10-19-hzb-post-transparent`), frame ms with MSAA 2×,
off → on: spawn 2.096 → 2.066 (−0.030), median 2.070 → 1.976 (−0.094),
75th percentile 2.075 → 1.997 (−0.078), crest 2.102 → 1.945 (−0.157),
large rock 1.718 → 1.400 (−0.318).

### Why it is on by default (2026-10-19)

1. **It saves time with MSAA too, at every pose measured.** The first
   version ran after the opaque pass. With MSAA, Godot's Forward+ then
   resolves the depth twice more (after the depth prepass and after the
   opaque pass, compute passes, ~0.10 ms together), and in open views that
   cost more than the culling saved, so it started off by default. Godot
   already resolves the depth at the end of every MSAA frame, before the
   post-transparent effects, so the effect now runs there and adds no
   resolve. (Reading the MSAA depth ourselves instead cost 0.28 ms;
   Forward+ has no in-pass depth resolve, only the mobile renderer does.)
2. **No holes in motion.** It tests against last frame's depth, so after a
   fast turn, a teleport or an origin shift, grass that last frame hid
   could be missing for a frame. Walking and turning fast at a large rock
   (`tools/hzb_rock.sh`) and teleporting (G: 100 m right, turned around)
   showed none.
3. **A still image differs in a few pixels** (`docs/perf/2026-10-19-hzb-default-on`):
   76 of 2 M at the spawn, at most 21/255, scattered over far grass near
   the horizon; not visible side by side. Godot's MSAA depth resolve
   averages the samples, so where a far blade covers part of a pixel the
   pyramid holds a depth nearer than the farthest sample, and a blade just
   behind it is culled though it showed in some samples.

### What would change it

- **Holes after all** (a camera move not tried, e.g. a teleport in a
  game): skip the test for a frame after a teleport or origin shift, or
  above a turn rate. Then the two-pass version (`docs/todo.md`).
- **An occluder depth buffer instead** ("Exact occluder depth for this
  frame" in `docs/todo.md`): the terrain and rocks rasterised into a small
  depth image each frame. No last-frame holes, but no grass hiding grass.

### History

The first measurement found almost nothing: 0 % at the spawn, 8 % at the
crest, with 0.14 ms overhead. Two flaws in the test caused it:

- Every blade was bounded as the tallest plant, with the height counted
  ~1.5 times (radius 4.0 m). That's fixed in step 3.
- A 2 × 2 texel test on the bounding cube's rectangle reached past the
  occluder's edge for near blades.

## Debug view: frozen culling (H)

H freezes the culling: the frustum planes, the camera position and the
distance centre (`player_position`) are kept, and chunk streaming stops. Fly
away (F) to see what the frozen view drew. H again goes back to live.

Blades are tinted by draw class:

| colour | class |
|---|---|
| cyan, blue, green, orange, purple, pink, grey, olive | segment tier 0 (nearest), 1, 2, … |
| the same, leaning to yellow | casts shadows |
| red | hidden (with `--occlusion-probe` or `--hzb-probe`, count mode) |

The yellow variants show only with grass shadows turned on (the default scene
has `ShadowCastingDistance = 0`).

How it works:

- `GrassField.CullFrozen` stores the frozen view (`FrozenCull`) and feeds it
  to `SubmitGpuFrame` instead of the live camera: the CPU chunk test and the
  compute's frustum use the frozen planes.
- The Frame block carries `frozen_centre` (w = 1 while frozen), so the
  compute measures distances from it, and thinning, LOD and near/far
  classes all stay as the frozen view had them. The blade shader still uses
  the live `player_position` for its own fades.
- `debug_tint` makes pass 3 replace each survivor's tip colour with its class
  colour (root at 35 %), so `grass.gdshader` is unchanged. With the probe,
  pass 1 marks hidden blades with `HIDDEN_FLAG` (16) in the `classes` buffer
  instead of dropping them.
- On a floating-origin shift, the frozen eye and centre move with the scene
  and each plane's distance is adjusted by `n · shift`.

With H off, the bench and the image are unchanged
(`docs/visual/2026-10-19-cull-freeze`, which has a picture of each view).
