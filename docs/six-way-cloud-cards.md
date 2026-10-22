# Six-way cloud cards

Relightable cloud cards baked from simulated clouds (option 3 in
`docs/sky-research.md` → "Photo fidelity with procedural clouds"). First
bake: 2026-10-20.

## Pipeline

1. **Source:** `~/projects/assets/Cumulonimbus_Field_1/` (Houdini 20.5 VDBs,
   frames f048–f165 of a growing storm field): one `density` grid, half
   float, 160 m voxels ("eighth" resolution), Y up, 106 × 78 km, towers up
   to 12 km tall. Each tower is a connected part of the grid, so a box
   isolates one.
2. **Bake** (`tools/bake_cloud_cards.py`, Blender 5.2 Cycles on the RX 6800):
   crops the field to the box, then renders orthographically along -Z, one
   render per sun direction (right, left, top, bottom, front, back), black
   world, transparent film. Saves one float `.npy` per light: premultiplied
   radiance per unit sun irradiance, and alpha = 1 − transmittance.
   ```
   blender -b --factory-startup --python tools/bake_cloud_cards.py -- \
     --vdb <file.vdb> --box x0,y0,z0,x1,y1,z1 --out <dir> --res 512 --samples 128
   ```
   `--save-blend <file> --blend-only` saves a scene to look at instead (EEVEE,
   blue sky). `--lights ...,sky` adds a sky-only reference render (see "Sky
   ambient").
3. **Pack** (`tools/pack_six_way.py`, tested): two RGBA DDS files in Unity's
   six-way layout, `pos` = right, top, back, alpha and `neg` = left, bottom,
   front, sky: the bake's sky-only render (linear, over the JSON's
   `sky_scale`) in place of a second copy of the alpha. The lightmaps are
   sRGB-encoded, divided by the JSON's `scale`, with their own mipmaps
   averaged in linear light (see "Dark edges"). The JSON also holds the
   card's size in metres.

## Material

Principled Volume, white, no absorption, Henyey-Greenstein g = 0.6, extinction
0.02 per metre per unit of grid density (a mean free path of tens of metres,
as in real cumulus). 64 volume bounces are enough: 256 and 1024 give the same
image. A front-lit cloud reaches about 70 % of a white surface's radiance.

## Pitfalls found

- **The far clip must reach past the whole volume.** Cycles renders nothing
  of a volume whose bounding box the camera's clip range cuts, even if the
  visible part is inside it. EEVEE draws it anyway. The camera stands 500 km
  out.
- **Crop the grid, don't mask it in the shader.** Masking the density in the
  material leaves Cycles marching the whole field: about 50 times slower.
  Geometry nodes resample the box into a dense grid (Get Named Grid → Sample
  Grid → Volume Cube → Set Material). The Set Material is needed because the
  generated volume has none.
- **Principled Volume multiplies its Density input by the `density` grid.**
  Feeding it the grid as well squares the density.
- Fedora's Blender logs an OpenColorIO version error and falls back to no
  colour management. That doesn't matter: the renders are raw linear values.
- **A few lights from the axes cannot stand for the sky.** Light from
  exactly the side grazes every limb, so six of them draw a light-and-dark
  outline on every lobe; use the sky-only render instead ("Dark edges").
  Isolate a lighting term by the scene's light, not only in the shader: the
  outline showed most with the sun below the horizon (skylight only), which
  pointed at the skylight; testing the sun term alone first blamed the bake.
- **Check the reference before tuning around an approximation.** The sky-only
  render existed from the start (to calibrate the six-map ambient); storing
  it costs one spare channel (`neg`'s alpha was a duplicate) and nothing on
  the GPU.
- **Godot mipmaps PNGs in sRGB bytes.** On premultiplied colour that darkens
  the edges of every mip level (45 % at mip 2); premultiplied or other
  linear-light data needs its own mip chain (a DDS, which Godot loads with
  its mips and without an import step).
- **A dark rim over a bright background is not always compositing.** Check
  the data first: radiance per unit alpha at the edge against the body, in
  the bake and in each lighting term, and compare with the bake's own
  overlapping lobes.

## Bakes

| card | source | box (VDB m) | extent | px | time |
|------|--------|-------------|--------|----|------|
| `f165_cloud7` | f165 | 32300,0,5600,42400,8900,16500 | 10.9 × 9.6 km | 512 × 451 | 4 min |
| `f165_cloud7_E` | f165, up-rezzed (setting E, `docs/cloud-detail.md`) | same | same | 512 × 451 | ~3 min, 64 samples |
| `f165_cloud7_S2` | f165, up-rezzed, E + edge skin (`docs/cloud-detail.md` → "Edge density") | same | same | 512 × 451 | ~3 min, 64 samples |
| `f165_cloud7_S2Eback` | S2's maps and alpha, E's back map (`docs/cloud-detail.md` → "The back-lit rim") | same | same | 512 × 451 | no bake: combined |
| `f165_cloud7_F` | f165, up-rezzed, E with `--fill 1.0` (`docs/cloud-detail.md` → "Edge density") | same | same | 512 × 451 | 5 min, 64 samples, 8 threads |
| `f165_cloud7_FEback` | F's maps and alpha, E's back map (as S2Eback) | same | same | 512 × 451 | no bake: combined |

Outputs live in `~/projects/assets/cloud_cards/`. The game's tower
(`assets/clouds/cloud7`) is `f165_cloud7_FEback` since 2026-10-21 (before
that `f165_cloud7_S2Eback`, kept as `assets/clouds/cloud7S2` for A/B with
`--tower-card=res://assets/clouds/cloud7S2.json`; before that
`f165_cloud7_S2`, `f165_cloud7_E`); the soft `f165_cloud7` bake is no longer in the
project. Packed lossless, mipmaps, no
alpha-border fix (that would bleed light into the transparent texels).

## In the game (2026-10-21)

The relit tower: `f165_cloud7` as one card of `CloudField`, drawn by the
photo-cloud loop in `shaders/sky.gdshader` (`cloud_dir.w < 0` marks it), so
it sorts back to front with the photo cards and gets their haze and fade.

- **Size:** `TowerScale` × the baked extent, 3 since 2026-10-21 (32.7 ×
  28.8 km: larger than real, for the look; `docs/visual/2026-10-21-tower-scale`).
- **Placement:** fixed relative to the viewer, `TowerDistance` 35 km at
  `TowerBearing` 255° (left of the golden-hour sun in the start view), base
  on the cloud base (`TowerBaseAltitude` 1.5 km), card bottom = base.
- **Light** (`shaders/six_way.gdshaderinc`, mirrored by `SixWayCard.cs`):
  the sun in card space (x card right, y world up, z towards the viewer),
  squared-component weights, the positive or negative map by sign (`pos`'s
  blue is *back*, -z). Times `scale`, times π (Cycles renders a white
  Lambertian surface under a sun of strength 1 at 1/π; Godot's lights carry
  the π), times the sun colour and `TowerSunlight`; plus the sky colour
  (horizon/zenith mix, as the photo cards) × `TowerSkylight` (0.8) × alpha;
  since replaced by skylight from the six maps, then by the sky bake (see
  "Sky ambient").
  Premultiplied: `col = L + col * (1 - alpha)`.
- **Layout check:** `SixWayCard.Load` rejects a JSON whose `positive` /
  `negative` lists differ from the shader's; tests check the frame (sun
  east → right map, behind the viewer → front map, …), the textures and a
  GPU parity of the blend.
- **Where:** F7 → Sky → "Relit tower": on/off, bearing, distance, size, sunlight,
  skylight; `--tower-bearing=DEG` on the command line. Shown with the photo
  clouds only. Cost ≈ 0.04 ms (`docs/perf/2026-10-21-six-way-cloud-card`).

## Sky ambient (2026-10-21)

The bake holds sunlight only (black world); the game adds the sky. Checked on
the up-rezzed tower E (`docs/cloud-detail.md`) against a Cycles reference:
bake light `sky` (no sun; a sky of radiance `--sky-up` 1 above the horizon,
`--sky-down` 0.2 below), compared by `tools/six_way_ambient_compare.py`
(`docs/visual/2026-10-21-cloud-detail/ambient-cycles-flat-sixmap.jpg`).

- **The backlit darkness is the preview's, not the game's**: with sky light
  at 20 % of the sun's irradiance the black core of a back-lit tower lifts to
  mid-grey with every ambient model.
- **Flat ambient** (the game: sky colour × skylight × alpha) has no form at
  all; best fit 0.58 × the sky radiance (the game uses 0.8), 20 % RMS error.
- **Six-map ambient** (the sky as six lights: zenith × top map, ground ×
  bottom map, horizon × the four side maps, × 2.03) has the lobes, a bright
  top and a darker base, but more crease contrast than Cycles: 18 % error.
  A fitted blend (0.23 flat + 1.25 six-map) only reaches 16 %.
- Neither is Nubis's ambient (`pow(1 − profile, 0.5) × exp(−ambient
  density)`), which needs the 3D field. Their Beer's law, "powder" and
  multiple-scattering terms approximate what the Cycles bake already holds.
- **The sky bake itself** (since 2026-10-21, `six_way_sky`): the reference
  render, packed into `neg`'s alpha and times the sky colour: exact for a
  sky of one colour with the ground at 0.2 of it (the bake's `--sky-down`,
  the game's former `six_way_ground`). It replaced the six-map ambient,
  whose six lights from the axes outlined every lobe ("Dark edges").

## Many towers, shading each other (2026-10-21)

F7 → Sky → "More towers": the tower card scattered 50 times around the
first (`TowerField`, half mirrored; a mirrored card flips the sun's x), and
cloud-on-cloud shadows: per pixel, the sun ray is followed to the planes of
up to 4 towers that may shade it (`CardShadow`, lists on the CPU, rebuilt
when the sun or the towers' settings change) and their alpha dims the
sunlight. Back light: towers in another's shadow lose their silver lining.
Front light: the shadows on the towers behind are too dark and blue (only
skylight left); to tune. Cost +0.04 ms GPU with the sky full of towers
(`docs/visual/2026-10-21-tower-shadows`).

The occluder's own plane smeared its silhouette in side light (seen nearly
edge-on): since then each occluder casts its shadow as a billboard turned
towards the sun, building up over the cloud's depth (as deep as wide), and
every occluder counts (a start/count per tower into one index list; 4 per
tower dropped up to 215). Cost +0.2 ms GPU with 50 towers
(`docs/visual/2026-10-21-sun-facing-shadows`).

## Dark edges where towers overlap (2026-10-21)

Where one tower stands in front of another, the front one shows a dark,
bluish outline (`docs/visual/2026-10-21-dark-cloud-edges`). The compositing
is consistent: the cards are premultiplied over black, the shader adds
`colour + background × (1 − alpha)`, the towers are sorted back to front,
and at mip 0 the GPU decodes the sRGB texels before filtering, so colour and
alpha are filtered alike. Shadows off and mip 0 leave the outline as it is.

- **The skylight drew most of it** (`docs/visual/2026-10-21-baked-skylight`,
  found with the sun below the horizon and behind the clouds, where the
  skylight is nearly all the light): the six-map ambient lights the cloud
  from six directions along the axes. Light from exactly the side grazes
  each limb: the side maps put a bright rim on every edge, the front map a
  dark one, together a light-and-dark line along every lobe. The Cycles
  sky-only render has none (edges as bright per unit alpha as the body:
  0.53–0.59 against 0.49; the six maps gave 0.42–0.47 at the edge and 0.85
  just inside it). Fixed: the card's skylight is that render now (`neg`'s
  alpha, "Sky ambient"); no cost (bench unchanged), and the lines are gone
  with the sun below the horizon, behind the towers and in front light.
- **The front-lit limb** (still there, softened by F): with the sun term
  alone a line remains in front light. In the front-lit map, S2's texels just
  inside the silhouette carry 0.067 of radiance per unit alpha against
  0.156 for the body (E: 0.052 against 0.113, over a 5 px ramp instead of
  2): a near-opaque cloud seen edge-on with the sun behind the viewer is dark
  at the limb, and S2's skin makes that limb a crisp line. Cycles draws the
  same lines between the lobes of the one cloud ("an outline on each lobe",
  `docs/cloud-detail.md`); over another, bright tower it reads as an outline,
  tinted blue because the skylight takes over where the sunlight drops. The
  side maps have no such limb (0.083 against 0.065).
- **Mipmaps** (fixed): Godot's importer averages a PNG's sRGB bytes. On
  premultiplied colour that loses light where alpha falls: at mip 2 the
  front-lit edges kept 0.050 per unit alpha instead of 0.092 (mip 0: 0.091),
  a darker rim on the distant towers (mip 1–3). The pack now writes DDS
  files with their own mip chain, averaged in linear light (level 0 the same
  bytes as before); Godot loads them as they are, without an import step.
  Same size and format: screenshots only, the edges of distant towers and
  small fragments a little lighter.

**F instead of S2** (`docs/visual/2026-10-21-fill-tower`): F has no skin but
a denser cloud throughout (50 m mean free path). Its front-lit limb is about
as dark per unit alpha (0.058 against 0.141 in the body), but over a wider
2.8 px ramp and without the skin's sharp step. In the game the dark-line
pixels drop by about half (110°: 1.9 → 1.0 %, 200°: 1.7 → 0.8 %,
290°: 1.6 → 0.8 %; pixels > 12 % darker than their 15 px median, sky band).
The shadow side F blackened in the sky-less previews is lit by the game's
skylight: the darkest tenth of the sky band is unchanged. The lobes are a
little softer. F (with E's back map) is the game's tower since then.

## Open

- Hybrid lighting: the cards lit, or at least shaded by each other, from a
  low-res volume of the cloud instead of the six-way blend and the flat
  card shadows (`docs/hybrid-cloud-lighting.md`, a plan).

- With the sky bake, S2 against F again: F was picked against the six-map
  skylight, whose outlines S2's skin sharpened
  (`--tower-card=res://assets/clouds/cloud7S2.json`).
- Sky ambient: the sky bake is in the game since 2026-10-21 (F7 → Sky →
  Relit tower → "skylight from the sky bake"; off = flat). It takes one sky
  colour: the horizon/zenith gradient is not in it.

- The box cuts a wisp at the card's left edge, and fragments of neighbouring
  clouds sit in its lower right. Masking by the cloud's connected component
  instead of the box would fix both.
- ~~A shader for `CloudField`~~: done, see "In the game". To judge: whether
  the sky ambient (alpha × sky colour, no occlusion) is too flat in the
  shaded parts, and the colour next to the warmer photo cards (the bake is
  white; the photo cards carry `photo_lit_tint`).
- ~~The bake is blurry (160 m voxels)~~: the tower is the up-rezzed bake
  since 2026-10-21 (`docs/perf/2026-10-21-uprezzed-tower`), with skylight 0.5.
- One tower, one texture pair: more cards want a `sampler2DArray` (like
  `cloud_sprites`) and a sprite list from the JSONs.
- The card always faces the viewer, so walking around it shows the same
  side; fine at 35 km, not for near clouds.
- More clouds and frames, and smaller fair-weather clouds: this field holds
  only cumulonimbus.
