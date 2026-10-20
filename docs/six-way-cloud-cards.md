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

Outputs live in `~/projects/assets/cloud_cards/` (not in the repo yet).

## Open

- The box cuts a wisp at the card's left edge, and fragments of neighbouring
  clouds sit in its lower right. Masking by the cloud's connected component
  instead of the box would fix both.
- A shader for `CloudField`: blend the six by the sun direction in card space
  (squared-component weights), multiply by `scale` and the sun colour, add sky
  ambient, composite premultiplied.
- More clouds and frames, and smaller fair-weather clouds: this field holds
  only cumulonimbus.
