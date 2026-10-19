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
5. **Class:** near (all segments) or far (fewer segments) by the blade's own
   distance against `FarBladeDistance` (25 m), each with or without shadows:
   4 classes, 4 draws (`GrassGpuField.Classes`).

Each blade's result goes to the `classes` buffer, and each batch counts its
classes.

**Pass 2, offsets.** One workgroup scans the batch counts into each batch's
first index per class, and writes the totals into the four indirect draw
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

### If it gets built: a horizon test

Plan (also in `docs/todo.md`, "Cull blades hidden behind hills"): a small
pass 0 marches the terrain outward from the camera, one thread per azimuth
column (e.g. 2048), and stores the highest elevation slope so far per
distance ring. Pass 1 then hides a blade whose top's slope is below the
horizon at its column and ring, conservatively (neighbouring columns, a
margin). It is exact for this frame, unlike Hi-Z culling from the last
frame's depth, which leaves holes after fast turns, teleports and origin
shifts. Worth it only if pass 0 costs well under ~0.03 ms.

## Debug view: frozen culling (H)

H freezes the culling: the frustum planes, the camera position and the
distance centre (`player_position`) are kept, and chunk streaming stops. Fly
away (F) to see what the frozen view drew. H again goes back to live.

Blades are tinted by draw class:

| colour | class |
|---|---|
| cyan | near |
| blue | far (fewer segments) |
| yellow | near, casts shadows |
| magenta | far, casts shadows |
| red | behind the terrain (with `--occlusion-probe`, count mode) |

Yellow and magenta show only with grass shadows turned on (the default scene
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
