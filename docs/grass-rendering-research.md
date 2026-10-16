# Efficient grass & foliage rendering — research notes

Consolidated findings from papers, talks and blog posts on modern grass/foliage
rendering, with guidelines and what they mean for *Endless Meadow*
(Godot 4.7, Forward+, MultiMesh chunks). Compiled 2026-10-12.

## Sources and how they were read

Not every source was available as text. Confidence differs accordingly.

| # | Source | Read from | Confidence |
|---|---|---|---|
| 1 | Jahrmann & Wimmer, *Responsive Real-Time Grass Rendering for General 3D Scenes*, I3D 2017 | Full paper text | High |
| 2 | McLaren, *Adventures with Deferred Texturing in Horizon Forbidden West*, GDC 2022 | Slides + speaker notes (110 slides) | High |
| 3 | Haar & Aaltonen, *GPU-Driven Rendering Pipelines*, SIGGRAPH 2015 Advances | Slide text | High (no speaker notes) |
| 4 | AMD GPUOpen, *Procedural grass rendering* (mesh shaders) | Full blog post | High |
| 5 | AMD GPUOpen, *Work graphs mesh nodes: procedural generation* | Full blog post | High |
| 6 | Epic, *Nanite Foliage* documentation (UE 5.7) | Official docs | High |
| 7 | Wohllaib, *Procedural Grass in Ghost of Tsushima*, GDC 2021 | **Only third-party summaries**; the talk is video-only | Medium: details below are as reported by others, not checked against the talk |
| 8 | 2Retr0, *GodotGrass* | Repository README | High (for what it claims) |
| — | Sanders, *Between Tech and Art: The Vegetation of Horizon Zero Dawn*, GDC 2018 | Not read (video). Cited by #2 and #4 for wind. | — |

---

## Guidelines (cross-source)

Each guideline lists the sources that support it.

### G1. Cull and thin per blade, on the GPU, by screen-space importance
Most of the cost saving comes from never drawing blades that don't change the
image. Three tests do almost all the work:
- **Frustum** (per patch first, then per blade).
- **Distance thinning**: keep a fraction of blades that falls with distance.
- **Edge-on orientation**: drop blades seen side-on, which cover under a pixel and only alias.

Occlusion culling helps much less in open fields.
- *Evidence #1*: in a nature scene with 168k candidate blades, culling removed
  ~75% of blades in visible patches "without decreasing the density
  significantly". Frame time fell from 12.8 ms to 8.1 ms. Blades removed by each test:

  | Test | Blades culled |
  |---|---|
  | Frustum | 79,533 |
  | Distance | 46,965 |
  | Orientation | 44,695 |
  | Occlusion | 6,025 |

  The counts overlap. In a 900k-blade field they removed 338k of 503k.
- *Evidence #3*: GPU culling of clusters plus backfaces removed 20–40% of triangles in
  *Assassin's Creed Unity*, but gave "<10%" of geometry time back. Culling pays most
  where geometry is dense and redundant, which describes grass.

### G2. Thin by a stable per-blade rank, and compensate width
Distance LOD should remove a stable subset of blades rather than swap meshes.
Use a fixed per-blade index or rank compared against a distance threshold, with
neighbouring blades given different ranks. Widen the survivors so coverage stays
constant, and fade the last blade's width with the fractional count so nothing pops.
- *#1, eq. 20*: blade culled if `id mod n < n · (1 − d_proj / d_max)`, where `d_proj` is
  the camera distance projected onto the ground plane. "Perspective density is
  stronger near the horizon than from above." This needs spatially sorted indices,
  otherwise bald patches appear.
- *#4*: `bladeCount = lerp(MAX, 2, saturate(d / END))`, `width *= MAX / bladeCount`,
  and the last blade's width is scaled by `frac(bladeCount)`.
- *#7 (reported)*: Tsushima drops 3 of 4 blades when moving to coarser, larger tiles.
- *#8*: tile-wise mesh swapping is "very noticeable". This is the counter-example.

### G3. Also reduce vertices per blade with distance, blending positions
Fewer blades is one axis of LOD; fewer vertices per blade is the other.
- *#7 (reported)*: 15 vertices per blade near, 7 far, with vertex positions blended
  toward the switch distance so there is no pop.
- *#1*: hardware tessellation level chosen per blade. *#4*: 8 vertices per blade (4 per edge)
  as a fixed budget inside a mesh-shader patch.

### G4. Make blades analytic curves with length preservation, not textures
Blades should be geometry shaped by a Bézier curve, not alpha-tested cards. Analytic
shapes avoid alpha-test overdraw and stay sharp at any distance.
- *#1*: a quadratic Bézier `v0` (root), `v1`, `v2` (tip). Forces move only `v2`. `v1` is
  derived from how far `v2` is pushed out:
  `v1 = v0 + h·up·max(1 − l_proj/h, 0.05·max(l_proj/h, 1))`.
  Length is restored with Gravesen's approximation `L = (2L0 + (n−1)L1)/(n+1)`,
  rescaling each segment by `h/L`. Shapes such as quad, triangle, quadratic and
  triangle-tip come from analytic interpolation of `t`.
- *#4*: `P1 = P0 + (0, h, 0)`, `P2 = P1 + dir·h·0.3`. Wind offsets `P2`, then
  `MakePersistentLength` restores the length.
- *#7 (reported)*: cubic Bézier with tilt, bend and facing parameters.
- *#2, #6*: alpha-tested foliage is the main cost problem in AAA (see G6). Epic
  explicitly advises "avoid alpha masking" for Nanite foliage.

### G5. Fight sub-pixel aliasing at the geometry level
Thin blades alias. Handle it where the geometry is built rather than with more MSAA:
- *#1*: **width correction**. Measure the blade's on-screen width `w_p`; for
  `w_p` in `[w_min, w_min + w_span]` blend the shape toward a plain quad
  (`Φ = 1 − clamp((w_p − w_min)/w_span)`, `t = t(1−Φ) + uΦ²`).
- *#1*: **orientation cull** (|view · blade width axis| > 0.9 means culled).
- *#7 (reported)*: **view-space thickening**. Push vertices sideways toward the camera
  when a blade is edge-on, so it never turns paper-thin.
- *#7 (reported)*: blend normals toward clump-level normals at distance, to stop
  specular aliasing.
- *#4*: lerp the normal 75% toward up (`lerp(up, n, 0.25)`) for a softer look.

### G6. Overdraw and quad overshading are the real foliage cost; decouple visibility from shading
Small or alpha-tested triangles waste GPU work: pixel shaders run in 2×2 quads, so
a triangle covering 4 pixels can cost 16 pixel-shader invocations. A depth
pre-pass followed by a depth-equal shading pass (*Horizon Zero Dawn*) transforms all
geometry twice and still suffers quad overdraw.
- *#2*: *Horizon Forbidden West* writes a 32-bit visibility buffer (micro-batch,
  primitive ID, instance), then classifies pixels in 128×128 "loose tiles" into
  full waves per shader and shades them in compute. Results on PS5 at 4K:

  | Scene | Pixel-shader waves vs. depth-equal | Vertices left after culling |
  |---|---|---|
  | Forest | 40% (276,500 → 111,180) | 32% |
  | Tall grass | 25% (330,786 → 85,528) | 55% |

  Effective foliage-pass time fell to 29–68% of before, depending on platform and
  scene. Grassland gained less than forest: "so much vertex work, and the culling
  is less effective."
- *#2*: software VRS (1×1 to 2×2, driven by distance and screen-space speed) won back 0.2–0.5 ms on base PS4.
- *#3*: deferred texturing plus an MSAA trick: 55% fewer pixel waves and 32% less G-buffer time.

### G7. Clump: neighbouring blades should share traits
Uniformly random blades read as fake. Real grass grows in tufts.
- *#7 (reported)*: Voronoi cells. Each blade knows its cell centre and takes height,
  colour, facing and lean toward the centre from it.
- *#1*: mix Poisson-disc-placed tufts with uniformly random single blades. Their
  random clumping "is beneficial for a natural grass distribution".
- *#8*: cellular-noise clump factor drives grouped rotation, height and bend.

### G8. Wind: a large travelling field plus small per-blade motion
- *#7 (reported)*: a scrolling 2D noise field gives gusts that bend blades, plus a per-blade
  sine bob with a phase from a hash and position.
- *#4* (after *Horizon Zero Dawn*): sine waves in x and z plus Perlin noise over time, applied to the tip.
- *#1*: wind strength scaled by blade alignment, `(1 − |ŵ·b̂|)`, and by
  uprightness, `((v2−v0)·up)/h`. Blades already pushed flat, or turned edge-on to the wind,
  move less. Frame-rate independence comes from `δ = (r + g + w)·Δt + d`.
- *#6*: Epic moved foliage wind from vertex offsets to skinning, because vertex offsets
  force conservative bounds and per-material binning.

### G9. Interaction: a persistent per-blade state beats per-frame recomputation
- *#1*: tip displacement lives in a "force map" texture. Collision strength `η` builds up
  (`η += d·d`), weakens the recovery force (`r = (Iv2 − v2)·s·max(1−η, 0.1)`) and decays
  over time (`η = max(η − aΔt, 0)`), so trampled grass stays down and slowly recovers.
  Colliders are sphere sets. The physics for 168k blades took 0.55 ms (GTX 780M).
- *#7 (reported)*: a displacement buffer of character positions, sampled by the compute shader.

### G10. Structure the world hierarchically and bound the work
- *#5*: World → Chunk (8×8) → Tile (8×8, one node per biome) → DetailedTile
  (16×16 patches). Far tiles are replaced by one sparse patch: 8 thread groups, 512 triangles,
  instead of 512 thread groups and 49,152 triangles. The chunk grid is capped (32×32) so
  output memory has a fixed upper bound. Work graphs ran 1.64× faster than
  ExecuteIndirect in this demo.
- *#1*: patches should hold equal blade counts, a multiple of the workgroup size,
  and be compact for tight bounds. Sort blades spatially inside a patch (Morton order suggested).
- *#7 (reported)*: per-tile textures (height, material, grass type, clumping, size,
  wind) are subsampled from parent to child tiles. Distant tiles fall back to artist textures.

### G11. Make shadows cheap
- *#7 (reported)*: grass doesn't cast real shadow-map geometry far out. The terrain is
  displaced to grass height with dithered depth writes, plus screen-space shadows for detail.
- *#2*: in the frame timeline, the shadow pass is mostly vertex work, which leaves room
  to run foliage shading on async compute alongside it.
- *#3*: GPU culling removed 30–80% of shadow triangles.

### G12. Far vegetation: volumetric aggregates, not billboards
- *#6*: Nanite Voxels. Clusters of up to 128 bricks of 4×4×4 voxels, rasterized front to back
  in depth buckets. Each voxel stores a *distribution* of normals, sampled
  stochastically per pixel. The switch from triangles to voxels happens automatically where
  voxels give lower error. A demo tree went from 3.5 GB to 29 MB on disk via
  assemblies (micro-instancing of parts).
- *#1* (future work) and Boulanger et al. 2009: geometry near, texture slices far.

---

## Applying this to Endless Meadow

### What we already do (and which source it matches)
Updated 2026-10-14. Grass costs 0.98 ms on the RX 6800 at the default spawn
(`--bench=5`), down from 2.09 ms. Each step is measured in `docs/perf/`.

| Current feature | Matches |
|---|---|
| Blades thinned by a low-discrepancy rank against a ~1/d² density curve; LODs are prefixes of the same point set, ending at the density floor | G2: *#1* eq. 20 in spirit, better than random index order |
| Thinned-out blades collapse to a point before any other vertex work | G1 (distance thinning, done in the vertex shader) |
| Survivors widen (`max_widen`) as density drops | G2: *#4* width compensation |
| Blades shrink away just before they're culled | G2: *#4* fractional last blade |
| LOD levels from 32 m use 2-segment blades (6 vertices instead of 12) | G3, without position blending: the switch is past where the shape difference shows |
| Shape derived in the shader from UV and rank; minimal instance data | G4 |
| Terrain height, slope, dryness and clump baked around the player (`WorldData`); blades fetch them, and roots follow the terrain mesh exactly | G10: *#7* per-tile world textures |
| Normal rounding; per-blade normals blend to a gust-tilted field normal at distance | G5: *#4*, *#7* |
| Scrolling wind noise plus flutter | G8 |
| Player push via `player_position` | G9 (stateless version) |
| Grass casts shadows only within 10 m; deeper grass is darkened by its depth below the surrounding canopy (`occlusion_depth`) | G11: *#7*, *#4* height-based self-shadowing |
| Value-noise clump factor for tip colour; height patches | G7 (partly) |

### Gaps, ranked by expected value for this project
Measured where possible (2026-10-14, notes in
`docs/perf/2026-10-14-grass-shadow-distance`). Of the remaining grass cost,
pixel shading is about 0.23 ms and shadows about 0.19 ms; the rest is
vertex work in the depth prepass, the colour pass and the shadow pass.

1. **Voronoi clumping (G7):** done. Blades of a tuft share height, facing,
   an outward lean and colour, fading out by 40 m; +0.085 ms
   (`docs/visual/2026-10-14-tufts`).
2. **Variable-rate shading (G6).** Godot 4 can drive hardware VRS from a
   texture (`Viewport.vrs_mode`), and RDNA2 supports it. Shading the grass at a
   coarser rate where that doesn't show is what won back 0.2–0.5 ms in *#2*.
   Not yet tried; its interaction with MSAA and the motion blur is unknown.
3. **Streak highlights (`ANISOTROPY`).** They cost 0.085 ms, because they switch
   every grass pixel to anisotropic lighting. Dropping them removes the
   glossy streaks toward the sun, so this is an artistic choice.
4. **Edge-on handling (G5):** view-space thickening is done. It cut the
   far-field flicker by two thirds and costs nothing
   (`docs/visual/2026-10-14-view-thickening`). Culling edge-on blades
   instead saved only 0.047 ms and thins the far field by 29 %.
5. **Pixel-width shape correction (G5):** tried and not applied. After the
   thickening it added flicker rather than removing it
   (`docs/visual/2026-10-14-pixel-width-strips`).
6. **GPU-driven per-blade culling (G1, G10).** Godot 4.7 *does* expose what this needs.
   We verified it in the 4.7 C# API docs:
   - `RenderingServer.MultimeshAllocateData(..., useIndirect: true)` creates an indirect command buffer.
   - `MultimeshGetCommandBufferRdRid` returns it (index count, **instance count**, …).
   - `MultimeshGetBufferRdRid` returns the instance buffer as a RenderingDevice buffer.

   A compute shader could therefore cull blades per chunk and write the
   surviving instances plus the count, with no CPU round trip. Since thinned
   blades already collapse at the top of the vertex shader, it would win back
   only their remaining vertex invocations: probably under 0.1 ms, for the
   largest change on this list.
   **Done 2026-10-16, and worth far more than that:** together with doing
   each blade's setup once instead of per vertex (and per pass), grass went
   1.29 → 0.64 ms with the compute included
   (`docs/perf/2026-10-16-gpu-driven-blades`). Godot 4.7.2 drops a
   MultiMesh's indirect command buffer without freeing it, and only makes
   one when the mesh is set: `GrassGpuField` frees it and makes a new
   MultiMesh to resize.
7. **Persistent trampling (G9).** A small force-map texture around the player with
   Jahrmann's decaying `η` would let trails persist and recover. This is a gameplay
   feel feature rather than a performance one.

Tried and not worth it: casting shadows from only half the blades (0.02 ms).

### Not applicable (yet)
- **Mesh shaders and work graphs (*#4*, *#5*)**: not available in Godot 4.7. The patch
  structure and hierarchical bounding are still useful design references for item 5.
- **Visibility buffer / deferred texturing (*#2*)**: would need engine-level renderer
  changes. Its lesson still applies: avoid alpha-tested foliage cards, keep
  grass triangles reasonably large far away (vertex LOD, quad correction), and avoid
  a separate depth-equal shading pass.
- **Nanite voxels (*#6*)**: an Unreal-only system. The idea of aggregating far foliage into a
  volumetric representation with a normal distribution is relevant only if the
  meadow gains trees or shrubs at distance.

---

## Measured: blades vs. alpha cards in this project (2026-10-12)

Same scene, same LOD thinning, wind, palette and lighting (shared via
`grass_common.gdshaderinc`); only the geometry differs. Cards: three quads per
clump, each showing a whole 4:1 grass strip from `grasses.png` (removed since;
in git history before 2026-10-14), alpha-tested with
alpha-to-coverage (MSAA 2x) and mip-scaled alpha; 1.5 clumps/m², density matched
by eye to the blades' ground coverage. Blades: 44/m², 12 vertices each.
RX 6800, 1600x900, vsync off; grass cost = frame time minus a no-grass baseline
(includes grass shadows within 20 m). Two runs each, within 1 fps of each other.

| View | Blades | Star cards | Triangle cards |
|---|---|---|---|
| Horizon (pitch −8°) | 2.11 ms | 2.26 ms (+7%) | 2.24 ms (+6%) |
| Looking into the grass (pitch −40°) | 1.58 ms | 2.27 ms (+44%) | 2.25 ms (+42%) |

Instances in view: 423k blades (~5M vertices) vs. 14.6k clumps (~1.5M vertices).
The cards process ~3x fewer vertices and still cost more: their cost is in
pixels (alpha-tested overdraw), so it grows when the grass fills the screen,
exactly the G6 failure mode. Star and triangle layouts cost the same.

Visual notes: cards give finer, more varied blades and a darker, deeper
undergrowth up close, but show bright speckles along cutout edges, become
blurry when the camera is very close (~280 texels/m), and read as rows of
short "hedges" from ~30 m once LOD thinning spaces them out. Blades stay
smooth with distance but look uniform, lawn-like.

---

## References
1. Jahrmann, K., Wimmer, M. *Responsive Real-Time Grass Rendering for General 3D Scenes.* I3D 2017. [PDF](https://www.cg.tuwien.ac.at/research/publications/2017/JAHRMANN-2017-RRTG/JAHRMANN-2017-RRTG-draft.pdf) · [project](https://www.cg.tuwien.ac.at/research/publications/2017/JAHRMANN-2017-RRTG/) · [demo code](https://github.com/klejah/ResponsiveGrassDemo)
2. McLaren, J. *Adventures with Deferred Texturing in Horizon Forbidden West.* GDC 2022. [write-up](https://www.guerrilla-games.com/read/adventures-with-deferred-texturing-in-horizon-forbidden-west) · [slides (.pptx, 580 MB)](https://d3d3g8mu99pzk9.cloudfront.net/JamesMcLaren/AdventuresWithDeferred_McLaren_James.pptx) · [GDC Vault](https://gdcvault.com/play/1027553/Adventures-with-Deferred-Texturing-in)
3. Haar, U., Aaltonen, S. *GPU-Driven Rendering Pipelines.* SIGGRAPH 2015 Advances in Real-Time Rendering. [slides](https://advances.realtimerendering.com/s2015/aaltonenhaar_siggraph2015_combined_final_footer_220dpi.pdf)
4. AMD GPUOpen. *Procedural grass rendering.* [blog](https://gpuopen.com/learn/mesh_shaders/mesh_shaders-procedural_grass_rendering/)
5. AMD GPUOpen. *GPU Work Graphs mesh nodes: procedural generation.* [blog](https://gpuopen.com/learn/work_graphs_mesh_nodes/work_graphs_mesh_nodes-procedural_generation/) · [preprint](https://gpuopen.com/download/Real-Time_Procedural_Generation_with_GPU_Work_Graphs-GPUOpen_preprint.pdf)
6. Epic Games. *Nanite Foliage* (UE 5.7). [docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/nanite-foliage)
7. Wohllaib, E. *Procedural Grass in Ghost of Tsushima.* GDC 2021. [GDC Vault](https://gdcvault.com/play/1027214/Advanced-Graphics-Summit-Procedural-Grass). Details here come from third-party summaries: [tigerabrodi.blog](https://tigerabrodi.blog/grass-in-ghost-of-tsushima), [gist.ly summary](https://gist.ly/youtube-summarizer/procedural-grass-systems-in-ghost-of-tsushima-achieving-art-direction), [WhiteWhale52 README](https://github.com/WhiteWhale52/GhostofTsushimaGrassRendering)
8. 2Retr0. *GodotGrass.* [repo](https://github.com/2Retr0/GodotGrass)
9. Further reading cited by #2: Burns & Hunt 2013, *The Visibility Buffer* ([JCGT](http://jcgt.org/published/0002/02/04/)); Karis 2021, *Nanite* ([PDF](https://advances.realtimerendering.com/s2021/Karis_Nanite_SIGGRAPH_Advances_2021_final.pdf)); Sanders 2018, *Vegetation of Horizon Zero Dawn* ([video](https://youtu.be/wavnKZNSYqU)).

### Follow-up: taller cards, thinner blades, edge-on culling

Blades became 1.5× taller (0.825 m) and half as wide (0.025 m). Cards became twice as tall (1.2 m), with the texture stretched vertically and the width unchanged. Measured with the same setup:

| Variant | Pitch −8° | Pitch −40° |
| --- | --- | --- |
| Blades | 329 fps (≈2.2 ms of grass) | 406 fps (≈1.7 ms) |
| Star cards | 247 fps (≈3.2 ms) | 247 fps (≈3.3 ms) |

Edge-on culling in `grass_cards.gdshader` fades, then collapses, quads whose horizontal facing |n·v| falls below a distance-dependent threshold (0 up to 12 m, 0.5 at 60 m). Collapsed quads produce no fragments. In this scene it changed nothing measurable (247 → 249 fps), because the cost comes from cards within about 12 m. Culling at every distance with a 0.85 threshold, which removes about two of three quads, gave 277 and 284 fps (+12–15%). So the technique works, but here its only payoff is near the camera, where removing quads is visible.

### Follow-up: doubled near density for blades

`NearDensityMultiplier = 2` on the blades doubles the density within 5 m, blending back to the base density by 7.5 m. Only the density curve changed: the full instance set doubles, the rank thinning hides half of it beyond 7.5 m, and the halving LOD plan gains one level. Only chunks within about 7 m use the new finest level. Instances rose 6% (423k to 448k), but the frame rate fell from 329 to 294 fps at −8° and from 406 to 353 fps at −40°, about +0.37 ms of grass. The near field is pixel and overdraw bound, so extra blades there cost far more than their share of vertices.

Later, `blade_width` went back to 0.05 m (twice 0.025 m). With the doubled near density, that measured 301 fps at −8° and 363 fps at −40°.

Later still, the boost's 5 to 7.5 m fade (a fixed 1.5x of its distance) turned out to be too short: walking, you saw the grass grow. `NearDensityFadeStart` and `NearDensityFadeEnd` now set the fade on their own, at 5 and 10 m, and in that fade the blades only the boost adds dither out at full height (`near_fade_dither`) instead of shrinking; the other blades keep their base-density height, so nothing grows as you walk. +0.06 ms of grass, most of it the `discard` (docs/perf/2026-10-15-near-density-radius). Moving the whole boost out to 10 m and fading it by 15 m cost +0.235 ms instead.

### Follow-up: distance regularity, shine, specular filtering

- **Crop-row look at distance.** Sparse prefixes of the R2 layout are nearly a lattice, and every chunk repeats it; four 90° chunk rotations didn't hide that. `grass_scatter` now jitters each instance by half the spacing of the sparsest LOD level containing it, derived from its rank, capped at 0.6 m. Because the offset is static, nothing swims. `BoundsMargin` went to 2.5 m to cover the jitter plus the taller blades' bend.
- **Shine.** Blades went from roughness 0.55 and specular 0.35 to 0.38 and 0.5, then were toned down to 0.46 and 0.42 because they were too bright toward the sun. Tuned by eye with the F7 panel: specular 0.1, with the fuzz (strength 0.35, power 3.25, sun 0.2) carrying the sheen away from the sun. A smooth "field normal" (ground normal tilted upwind by the travelling gusts only) replaces the plain ground normal in the normal blend, so gusts move sheets of reflected sky.
- **Specular filtering (G5).** Between 12 and 60 m the per-blade normal blends to 85% field normal and roughness rises to 0.55, the Tsushima-style clump-normal idea. Blades there are sub-pixel and their own highlights only sparkle.
- **Cost:** 297 and 354 fps (was 301 and 363), within noise.

### Follow-up: fuzz, directional highlights, root occlusion

- **Fuzz (sheen lobe).** Fine hairs brighten blades seen edge-on, lit by the whole sky. The sky gradient moved to `sky_common.gdshaderinc` with its colours as global shader parameters, so the sky and the grass evaluate the same function; the sky renders identically. Blades add `sky(reflect dir, kept above the horizon) × fuzz_color × fuzz_strength × (1 − |n·v|)^fuzz_power` as emission. The sun's share is Godot's `RIM`, which only direct lights feed. A `sun_direction` global, set by `SunGlobals.cs`, warms the horizon on the sun's side as the sky does.
- **Directional highlights.** `TANGENT` runs along the bent blade and `ANISOTROPY = 0.6` stretches highlights into streaks along the blade. This fades out with the distance filter, where normals are the field normal.
- **Root occlusion.** Reflections (`SPECULAR`) and fuzz fall to 15% at the root and reach full strength at 80% of the blade height, since neighbours hide the sky from the lower blade.
- **Cost:** 285 and 335 fps (was 297 and 354), about +0.15 ms.
