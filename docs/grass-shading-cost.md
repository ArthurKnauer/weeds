# Grass shading cost: anisotropy, fuzz and rim, transmission

Research for making the blade lighting cheaper without losing its look
(2026-10-22). Numbers: Apple M5, `--bench-breakdown`
(`docs/perf/2026-10-22-bench-breakdown`): the grass costs ~5.1–5.4 ms and
unshaded blades save ~4.9 ms of it, so the lighting is the grass cost. Of
that: anisotropy ~1.2, fuzz and rim ~1.0, transmission ~0.93, glints
0.2–0.8 (noisy).

## 1. What each term costs today, from the code

**Anisotropy** (`ANISOTROPY = blade_anisotropy * (1 - v_far)` in
`grass.gdshader`). Writing it costs three things:

- Godot interpolates TANGENT and BINORMAL to the fragment shader (two more
  vec3 interpolants; the fragment reads them for `v_aniso_tangent/binormal`).
  On a tile-based GPU every interpolant is written per vertex and read back
  per tile.
- Godot's scene shader takes its anisotropy path: it bends the normal for
  the sky reflection (IBL) along the binormal. With `blade_specular = 0.15`,
  f0 is 0.0036, so that reflection is faint.
- Our `canopy_light` (Godot's `light_compute` re-implemented) takes the
  anisotropic GGX branch: two `length()`s, more divisions, more registers.
  This only runs inside the specular fade (< 60 m); beyond it f0 is 0 and
  the specular is skipped.

The look the user values, a shine along the whole tip under the sun, comes
from the third item. The first two are overhead for that look.

**Fuzz** (`grass_fuzz`, emission). Per pixel:

- `sky_horizon` and `sky_gradient` convert three global sRGB colours to
  linear on every call (`sky_srgb_to_linear`: a `pow(vec3, 2.4)` each).
  That is 9 scalar `pow`s per pixel for three values that are constant over
  the frame. The compiler can't fold them: globals live in a buffer.
- Two `normalize`s and a `pow(…, 2.0)` in `sky_horizon`, a `pow` for the
  horizon falloff, a `reflect`, and `pow(edge, fuzz_power)`.

The rim (`RIM`, in `canopy_light`) adds one more `pow` per light.

**Transmission** (`grass_transmission` in `GRASS_LIGHT`): one dot product
and `canopy_forward_scatter`, a `pow` with `forward_scatter_power`. Cheap
ALU, so its 0.93 ms says each term's cost is multiplied by something. See 2.

## 2. Why simple ALU costs ~1 ms: invocations per pixel

At 1600x900 the grass covers maybe 1 M pixels. 1 ms for a few `pow`s
there means either the fragment shader runs several times per covered
pixel, or removing a term frees registers and raises occupancy. Likely
reasons for the first:

- **Quad overdraw.** GPUs shade 2x2 quads. A blade a pixel or two wide fills
  only a few lanes of each quad it touches, and the helper lanes are paid
  for anyway. For pixel-sized triangles this wastes up to 4x
  ([Fatahalian et al. 2009](https://www.microsoft.com/en-us/research/?p=159994)).
- **MSAA edges.** With 4x MSAA a pixel that several blades cover is shaded
  once per blade. Grass is almost all edges.
- The depth prepass and the M5's hidden-surface removal stop most of the
  overdraw *between* blades, but neither removes the two effects above.

That number decides the screen-space question, so measure it first
(experiment E0).

## 3. Screen space (the first idea)

A screen-space pass shades each pixel once, whatever the triangles. That
removes quad and MSAA redundancy for the terms it takes over. In Godot 4.7
it would be a `CompositorEffect` after the opaque pass (as `HzbEffect` and
`SunShaftsEffect` are), reading depth and the prepass's normal_roughness
buffer (`needs_normal_roughness`, read from `forward_clustered` /
`normal_roughness`, stored in an encoded format;
[docs](https://docs.godotengine.org/fr/4.x/classes/class_compositoreffect.html)).

What each term needs per pixel, and whether screen space has it:

| input | fuzz | anisotropic shine | transmission |
|---|---|---|---|
| normal | normal buffer (after the field normal blend, not the plant's own) | same | plant normal: not available |
| blade tangent | – | **from the normal**: `normalize(up - n·(n·up))`. The blade's side axis is horizontal, so up projected onto the blade's plane is its long axis | – |
| canopy depth (sky visibility, sun through) | not available: rebuild from world position minus a canopy height, or drop | not available | not available |
| sun shadow | not needed (emission) | **needed**: the shadow map isn't readable there, so the shine would leak into shadows | needed |
| grass mask | needed: no custom render target; stencil (Godot 4.5+) or a roughness code | needed | needed |

Problems:

- **Only the fuzz fits.** Fuzz is emission: additive, unshadowed, so a pass
  can add it to the colour afterwards. The shine and the transmission are
  sunlight and need the shadow, which only `light()` has.
- **Edges.** The fuzz lives at blade edges, exactly where a resolved MSAA
  normal buffer averages several blades. Check how Godot resolves
  normal_roughness under MSAA before building on it.
- **Bandwidth on a tile GPU.** The prepass would store an extra render target
  for all geometry, and the pass reads it back. Measured elsewhere: a
  visibility buffer for 200 k grass instances was 44 % *slower* than forward
  on Apple Silicon. Its second pass missed the cache, and the GPU's hidden
  surface removal already gave forward most of the gain
  ([Cinevva](https://app.cinevva.com/blog/2026-05-06-open-world-browser-part-21-visibility-buffer)).
- **Sky visibility.** Without the canopy depth, fuzz would glow at the root
  as at the tip. Rebuilding it costs world-function ALU per pixel, perhaps
  more than the fuzz.

So screen-space fuzz is worth a prototype only if E0 shows several
invocations per pixel *and* E1 leaves real cost behind.

## 4. Cheaper forward alternatives that keep the look

- **Hoist the constant work (fuzz).** Convert the three sky colours to
  linear once: on the CPU into linear global parameters, or per vertex. The
  look stays the same to within rounding. The terrain's far-ground fuzz uses
  the same function and gains too.
- **Per-vertex terms.** The highlight of a strand depends on its tangent and
  the half vector. The tangent doesn't change across a blade's width, only
  along it, and near blades have up to 16 segments. A strand specular (the
  Kajiya-Kay form, `pow(sqrt(1 - (T·H)²), k)`, or our anisotropic GGX with T
  per vertex) can be computed in `vertex()` and interpolated. Its cost then
  scales with vertices, not with (over-shaded) pixels. It does not apply
  in the shadow pass. Transmission's forward-scatter `pow` and the fuzz's sky
  colour are smooth too. Keep per pixel what varies across the width: the
  edge term `pow(edge, fuzz_power)` from the rounded normal, and the
  shadow (`ATTENUATION`, only in `light()`).
- **Anisotropy without `ANISOTROPY`.** Derive the tangent from the normal
  (as in the table) inside `light()`, keep our anisotropic GGX, and stop
  writing `ANISOTROPY`. That drops the TANGENT/BINORMAL interpolants and
  Godot's bent-normal sky reflection. Cheaper still: a single-lobe strand
  term instead of GGX, tuned against screenshots.
- **Shading LOD.** Beyond some distance, blades are a pixel wide and every
  term can be per vertex. Near blades keep the per-pixel edge terms.

## 5. Experiments, in order

Each one is a perf change: bench before and after (`tools/metal_bench.sh`
on the M5, and `--bench` on the RX 6800), screenshots, and the pixel diff.

- **E0, measure the redundancy.** Grass cost with MSAA off vs 4x
  (`--msaa=`). Add a breakdown step for the directional soft-shadow quality
  (project: `soft_shadow_filter_quality=3`, which every grass pixel pays).
  If possible, read fragment invocations per draw from an Xcode GPU frame
  capture. This tells whether screen space or cutting the shader is the lever.
- **E1, fuzz: sky colours in linear once.** No visible change expected (diff
  ≈ 0). Bench the fuzz step again.
- **E2, anisotropy without `ANISOTROPY`.** Tangent from the normal in
  `light()`. Expect a near-identical image (the faint sky reflection loses
  its stretch).
- **E3, per-vertex strand shine and forward scatter.** Compare the shine
  along the tip in a low-sun screenshot pair (`--preset` with the sun ahead).
- **E4, screen-space fuzz prototype** (`CompositorEffect`), only if E0/E1
  leave it worth it.
- **E5, shading LOD for far blades.**

Bench note: on the M5 some breakdown steps vary 0.5–1.7 ms between runs.
Anisotropy, transmission, fuzz and unshaded blades repeat within ~0.1 ms,
so they can be compared.

## 6. Results so far

**E0** (`docs/perf/2026-10-22-shading-redundancy`). The redundancy is real
and comes from MSAA: at the same pixel count the grass costs 1.8–2.0 ms
without MSAA and 5.0–5.1 ms with the project's 4x. The frame without grass
and the unshaded grass (~0.25 ms) don't change, so the blade lighting runs
about 3x per grass pixel at 4x (~4.7 vs ~1.6 ms): blades are almost all
edges, and each blade that covers a sample shades the pixel. The near fade
mode (alpha pass or dither) doesn't change this. Each term scales about
alike: fuzz and rim ~1.0 → 0.25–0.4, anisotropy ~1.1 → 0.65–0.8,
transmission ~0.9 → 0.15–0.4 ms. The directional soft-shadow filter costs
~0.5 ms a frame (quality 3 vs 1), with or without MSAA. Quad overdraw was
not measured separately; an Xcode frame capture was left out.

**E1** (`docs/perf/2026-10-22-fuzz-linear-sky`). Applied: the shaders read
linear copies of the sky colours that `ShaderGlobals` keeps. The image is
identical (≤ 57 pixels differ by 1/255). The gain is within the bench
noise (grass 5.09 → 5.06 ms, runs spreading 0.1–0.6 ms).

**E2** (`docs/perf/2026-10-22-anisotropy-from-normal`). Applied: the
blades no longer set `ANISOTROPY`, `TANGENT` or `BINORMAL`; `canopy_light`
builds the frame from up projected onto the flat blade normal, and two
`vec4` interpolants go. The image is the same but for Godot's anisotropic
sky reflection (1/255 darker over ~16–19 % of the pixels, a few sparkle
specks). No measurable gain: grass 4.07 → 4.14 ms in three alternated
pairs of `--bench-steps=unshaded,anisotropy`, the frame with unshaded
blades 6.77 → 6.73 and without anisotropy 10.40 → 10.45 (±0.05). So the
tangent interpolants and the bent-normal IBL cost nothing visible on the
M5: the anisotropy's cost (~1 ms at 4x) is the GGX in `light()` itself.
On the RX 6800 the gain shows: grass 0.541 → 0.526 ms (±0.003, three
alternated rounds).

**E3** (`docs/perf/2026-10-22-strand-shine-per-vertex`). Applied. RX 6800:
grass 0.526 → 0.498 ms (−5 %; −8 % with E2, from 0.541), noise ±0.003;
budget 0.61 → 0.55 ms. Not benched on the M5. The blades
work out the sun's specular (cndotl × D × G and its Schlick part, the f0
stays per pixel) and the forward scatter's `pow` in `vertex()`, in the
spare slots of the canopy depth's varying. Diffuse, rim, fuzz, glints and
the shadow stay per pixel. The interpolated terms are clamped at 0: MSAA
edge pixels extrapolate them, which first left black specks. Look: sun
behind nearly unchanged (mean 0.13/255); facing the sun the shine is a
little broader and brighter (mean 0.6–0.9/255), and near the sun the
dotted per-sample specks along the blade edges join into continuous
streaks.

**What follows.**

MSAA is the player's choice (pause menu, Graphics), not a lever for the
grass cost: the lighting has to be affordable at every setting, and the
~3x at 4x is what a player who picks 4x pays. What we can change is how
much each invocation costs, and which terms run per invocation at all.

- **E3 (per vertex)** takes the terms it moves out of the multiplier,
  including the two that screen space can't do (they need the shadow).
  Vertex work doesn't grow with MSAA. E2 showed that the anisotropy's
  cost is its per-invocation GGX, not the interpolants around it, which is
  what E3 moves to the vertices. Done: −0.028 ms on the RX 6800.
- **E4 (screen-space fuzz)** would take the fuzz out of the multiplier too,
  but the fuzz and rim are only ~1.0 ms at 4x and ~0.3 ms at one invocation
  per pixel: at most ~0.6 ms saved, and only with MSAA on, before the pass,
  the normal-buffer reads and the resolved normals at the edges. Low
  priority.
- The bench drifts on the M5 (the with-grass frame moves by up to
  1.8 ms within a run, up in E1's runs, down in E2's, also in nominal
  thermal state), so 0.2 ms changes need a steadier baseline first
  (to-do list). Until then compare the frames from the middle of a run
  ("frame without X"), steady within ±0.05 ms.

## 7. What MSAA shades, and whether the lighting can move to screen space

MSAA keeps several *coverage and depth* samples per pixel (4 at 4x), but
it doesn't light them separately: each triangle that covers at least one
of a pixel's samples runs the fragment shader **once** for that pixel, and
its colour goes to the samples it covers. The resolve then averages the
samples. A pixel inside one triangle is shaded once, as without MSAA; a
pixel on an edge is shaded once per triangle meeting there. So MSAA does
need the lighting: every sample needs a colour, and in a forward renderer
that colour is the lit result. On flat geometry few pixels are edges and
MSAA is nearly free; grass blades are a pixel or two wide, almost every
grass pixel is an edge between two to four blades, hence ~3x.

**Lighting in screen space** (a deferred pass: draw the blades' surface
data, light each pixel afterwards) would decouple the two. The catch is
what it lights at an edge pixel, where four samples can belong to three
blades:

- **Per sample** (what deferred renderers do at MSAA edges): correct, but
  on grass that is ~every pixel, so as many lighting invocations as today,
  plus storing and reading a G-buffer per sample. No gain.
- **Once per pixel, on resolved inputs** (averaged normal, colour, …): the
  cost of MSAA off (~1.6 ms instead of ~4.7 ms at 4x), but the edge's blades
  share one averaged normal, and the fuzz and the anisotropic shine are
  edge effects that depend on exactly that normal. The geometry stays
  antialiased; the lighting at the edges would look like MSAA off.
  Plausibly acceptable for grass, but it changes the look and needs
  screenshots to judge.

And in Godot 4.7 it is a large build:

- Forward+ has no deferred path. A `CompositorEffect` can read depth and
  the prepass's normal_roughness buffer, nothing more: no albedo, no
  per-blade data (translucency, canopy depth, the dry/lush tint), and no
  custom render targets from a spatial shader. The grass would have to
  pack what the lighting needs into what Godot writes (normal and
  roughness), or draw itself a second time into its own buffers.
- The directional shadow map isn't readable from a compositor effect. The
  shine and the transmission need it; we'd render our own sun shadow or
  lose the shadowing.
- On the M5's tile GPU, writing and re-reading a G-buffer costs bandwidth
  that forward never pays; elsewhere a visibility buffer for grass was
  44 % slower than forward on Apple Silicon (section 3).
- The gain only exists with MSAA on. With MSAA off the forward pass already
  shades each pixel about once, and the deferred pass would add its own
  cost on top.

Conclusion: moving the whole lighting to screen space could save up to
~3 ms at 4x, but only by lighting the edges once with averaged inputs
(a look change), only for players with MSAA on, and through a pipeline
Godot doesn't offer (G-buffer, shadow map). Per-vertex terms (E3) attack
the same multiplier, keep the per-blade edges, cost nothing extra with
MSAA off, and stay inside the forward renderer: try them first.

## 8. Registers and occupancy on the RX 6800 (G-T2, 2026-12-07)

First part of G-T2 (`docs/todo.md`): what the compiled pipelines need,
read from an RGP capture of the bench pose at 4x MSAA
(`docs/perf/2026-12-07-rgp-capture/`, setup in `docs/rgp-profiling.md`)
with `tools/rgp_code_objects.py`. The capture holds the code object of
every pipeline alive at that frame, with RADV's (ACO's) register counts,
but not their names. To name them, one capture was taken with a tag
constant in each shader's `vertex()` and in `fragment()` (on `ALBEDO`
and on `NORMAL`) of grass, flower cards and terrain, then reverted.
Matching on the shaders' own literals alone misled: the three
interleaved-gradient-noise constants (0.0671, 0.00584, 52.98) are in
Godot's shadow filtering too, so every lit pipeline "matched" the grass.

All graphics stages run as wave64. None spill (scratch 0). VGPRs; ISA
size per stage:

| material | depth / shadow pipelines (vertex · pixel) | lit, large (vertex · pixel) | lit, small (vertex · pixel) |
|---|---|---|---|
| grass blades | 3 × 32 · 8 VGPRs (2.4–2.7 KB · ~0.1 KB) | 64 · **168** VGPRs (6.2 · 51 KB) | 64 · **96** VGPRs (5.8 · 21 KB) |
| flower cards | 4 × 48–56 · 16 (12 KB · 0.6 KB) | 56 · 168 (26 · 52 KB) | 56 · 96 (26 · 21 KB) |
| terrain | 4 × 32 · 8 (5.3–5.6 KB · ~0) | 32 · 168 (12 · 72 KB) | 32 · 80 (11 · 42 KB) |
| an untagged Godot material (boulders?) | | 56 · 168 (3.5 · 47 KB) | |

Both lit variants carry the `ALBEDO` and `NORMAL` tags, so neither is
the depth prepass. The likely explanation: Godot 4.7's Forward+ first
builds an *ubershader* pipeline that reads its specialization constants
at run time, then compiles a specialized one in the background and
switches to it. The large variants would be the ubershaders, the small
ones the specialized pipelines (constants folded, less than half the
ISA; for grass and cards they were created later).

**The frame draws the small blade variant** (RGP, Event timing grouped
by state bucket, filtered by internal pipeline hash
`0xfbc2076f5ad4511a`): its five `vkCmdDrawIndexedIndirect` calls have
exactly the bench's blades per segment tier as instance counts. The large
blade variant (`0x6c593b5119992853`) is not used. Durations include
the trace's overhead (the frame took 3.2 ms traced vs ~1.88 ms in the
bench), so only their ratios count:

| tier (segments) | blades | colour pass | per blade |
|---|---|---|---|
| 16 (nearest) | 2,199 | 152 µs | 69 ns |
| 5 | 9,602 | 254 µs | 26 ns |
| 3 | 22,944 | 152 µs | 6.6 ns |
| 2 | 33,429 | 121 µs | 3.6 ns |
| 1 | 23,132 | 58 µs | 2.5 ns |
| all | 91,306 | 737 µs summed | |

The draws overlap: first to last is 627 µs. (RGP's state bucket rows
show that span, not a sum, even in its "serialized" grouping: compare
only per-event durations.) The two nearest tiers, 12 % of the blades,
take 55 % of the blade colour draws: near blades cover many pixels, so
the cost there is per pixel.

Other events in the frame (same capture, same overhead):

- **Grass depth-only pipeline** (`0xe0ca343a6f53e81d`, 8-VGPR pixel
  shader): 37 / 87 / 69 / 41 / 16 µs per tier (nearest first), 251 µs
  summed, early in the frame: the depth prepass. The blades cast no
  shadows (`ShadowCastingDistance = 0` in `main.tscn` since the canopy
  shadow took over, commit 3690379; the bench's `shadows` step measures
  0.000 ms), and the other two grass depth pipelines
  (`0x634d9082e383b0c0`, `0x789f9d864384b229`) draw nothing in this frame.
- **The sky** (`vkCmdDraw(3, 1)`, a full-screen triangle; 64-VGPR pixel
  shader, 8/16 waves; 665k pixels shaded): **255 µs**, tied with the 5-segment
  blade tier (254 µs) as the frame's largest single draw. Not grass.
- Instanced quads (`vkCmdDrawIndexed(6, 3300)`, likely the motes): 12 µs.
  A chain of halving compute dispatches (HZB or bloom mips): ~10 µs.
- RGP shows occupancy as waves of 16 per SIMD (64 VGPRs → 8/16), the
  rule used above.

Internal pipeline hashes in this capture, for RGP's filter box: grass
depth `0xe0ca343a6f53e81d` (used), `0x634d9082e383b0c0`,
`0x789f9d864384b229` (unused); cards lit `0xcf27304d98d0583b` (96) /
`0x781ac857f4e1162a` (168); terrain lit `0x0806d7e7f571c658` (80) /
`0xc5a6695be2f4591e` (168).

What follows from it:

- **168 VGPRs is Godot's lit pipeline, not ours.** Every lit material
  lands there, including a plain one with a 3.5 KB vertex stage. The
  depth and shadow passes, where our code runs without Godot's lighting,
  need only 8–16 VGPRs in the pixel shader.
- **Occupancy, from RADV's figure:** RADV reports the waves per SIMD a
  shader allows on a scale of 32 (floor(1024 / VGPRs), at most 32; RDNA2
  itself runs at most 16 waves per SIMD, so halve it). 168 VGPRs → 6/32
  (3 of 16 waves), 96 → 10/32 (5 of 16), 80 → 12/32 (6 of 16). 128, 96,
  80, 72 and 64 VGPRs are the steps for 4, 5, 6, 7 and 8 of 16. The
  blades draw with 96, so the next wave needs 16 fewer VGPRs (80).
- **The blade pass is latency bound, not throughput bound.** RGP's
  instruction timing for the costliest blade draw (5-segment tier, event
  200; 77 of its 18,174 pixel waves sampled), summed over all 1,528
  instructions with `tools/rgp_read.py`: VALU 57 % of the shader's issue
  latency (1,115 instructions per wave), waits on vector memory
  (`s_waitcnt vmcnt`) 19 % (25 waits), on scalar loads (`lgkmcnt`) 7 %,
  SALU and branches 13 %, the loads themselves 3 %, the export 0.6 %; no
  single wait passes 2.3 %. RGP's *Hardware utilization* (each unit's busy
  share while the analysed waves ran) shows no unit near its limit:
  **VALU 41 %, VMEM 10 %**, SALU 2.5 %, SMEM 1.5 %. The sky's full-screen
  shader, with full waves and 8/16 occupancy, keeps its VALU 57 % busy.
  So the blade waves mostly wait (on dependent arithmetic and on memory)
  with too few waves per SIMD to cover it. More occupancy (fewer VGPRs:
  80 for 6 of 16 waves) and fuller waves both attack that; fewer or
  shorter instruction chains per pixel (the lighting terms, sections 1–5)
  help either way. (A first reading of the single hottest wait, 2.3 %,
  suggested occupancy didn't matter: summed over all instructions and with
  the utilization bars, it does.)
- **The blade pixel waves are half full.** RGP's Workload panel: event
  200 shades 554,924 pixels in 18,174 pixel-shader waves, **30.5 of 64
  lanes per wave (48 %)**; the sky's full-screen triangle 665,167 in
  10,422, 63.8 of 64. (Its "Total threads" is the shaded pixels plus one
  per primitive wave.) Thin blades leave half of each wave's lanes idle,
  and since the waves' cost is mostly ALU, which runs for the whole wave,
  the blades pay about twice per pixel shaded. Whether "Shaded pixels"
  counts the 2x2 quads' helper lanes is not documented. RGP's
  per-instruction *Average active lanes* needs an RX 9000 GPU and AMD's
  shader instrumentation, so it isn't available here.
- The flower cards' vertex stage is the heaviest vertex stage here
  (48–56 VGPRs, 12 KB of ISA in the depth passes, 26 KB in the lit one,
  for a quad): their per-vertex setup, as "GPU-drive the flower cards
  too" in `docs/todo.md` says. Its cost needs RGP's event timing.
