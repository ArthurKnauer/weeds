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
   blue sky).
3. **Pack** (`tools/pack_six_way.py`, tested): two RGBA PNGs in Unity's
   six-way layout, `pos` = right, top, back, alpha and `neg` = left, bottom,
   front, alpha. The lightmaps are sRGB-encoded, divided by the JSON's
   `scale`. The JSON also holds the card's size in metres.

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

## Bakes

| card | source | box (VDB m) | extent | px | time |
|------|--------|-------------|--------|----|------|
| `f165_cloud7` | f165 | 32300,0,5600,42400,8900,16500 | 10.9 × 9.6 km | 512 × 451 | 4 min |

Outputs live in `~/projects/assets/cloud_cards/`; `f165_cloud7`'s two PNGs
and JSON are copied to `assets/clouds/` (lossless, mipmaps, no alpha-border
fix: that would bleed light into the transparent texels).

## In the game (2026-10-21)

The relit tower: `f165_cloud7` as one card of `CloudField`, drawn by the
photo-cloud loop in `shaders/sky.gdshader` (`cloud_dir.w < 0` marks it), so
it sorts back to front with the photo cards and gets their haze and fade.

- **Placement:** fixed relative to the viewer, `TowerDistance` 35 km at
  `TowerBearing` 255° (left of the golden-hour sun in the start view), base
  on the cloud base (`TowerBaseAltitude` 1.5 km), card bottom = base.
- **Light** (`shaders/six_way.gdshaderinc`, mirrored by `SixWayCard.cs`):
  the sun in card space (x card right, y world up, z towards the viewer),
  squared-component weights, the positive or negative map by sign (`pos`'s
  blue is *back*, -z). Times `scale`, times π (Cycles renders a white
  Lambertian surface under a sun of strength 1 at 1/π; Godot's lights carry
  the π), times the sun colour and `TowerSunlight`; plus the sky colour
  (horizon/zenith mix, as the photo cards) × `TowerSkylight` (0.8) × alpha.
  Premultiplied: `col = L + col * (1 - alpha)`.
- **Layout check:** `SixWayCard.Load` rejects a JSON whose `positive` /
  `negative` lists differ from the shader's; tests check the frame (sun
  east → right map, behind the viewer → front map, …), the textures and a
  GPU parity of the blend.
- **Where:** F7 → Sky → "Relit tower": on/off, bearing, distance, sunlight,
  skylight; `--tower-bearing=DEG` on the command line. Shown with the photo
  clouds only. Cost ≈ 0.04 ms (`docs/perf/2026-10-21-six-way-cloud-card`).

## Open

- The box cuts a wisp at the card's left edge, and fragments of neighbouring
  clouds sit in its lower right. Masking by the cloud's connected component
  instead of the box would fix both.
- ~~A shader for `CloudField`~~: done, see "In the game". To judge: whether
  the sky ambient (alpha × sky colour, no occlusion) is too flat in the
  shaded parts, and the colour next to the warmer photo cards (the bake is
  white; the photo cards carry `photo_lit_tint`).
- The bake is blurry up close (160 m voxels): at 35 km a texel is ~0.5
  pixels, nearer it softens. A half- or full-resolution VDB bake would
  sharpen it.
- One tower, one texture pair: more cards want a `sampler2DArray` (like
  `cloud_sprites`) and a sprite list from the JSONs.
- The card always faces the viewer, so walking around it shows the same
  side; fine at 35 km, not for near clouds.
- More clouds and frames, and smaller fair-weather clouds: this field holds
  only cumulonimbus.
