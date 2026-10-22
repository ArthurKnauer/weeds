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
