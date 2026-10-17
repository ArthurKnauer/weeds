# Reference projects

Godot grass plugins and open projects that do something similar to this one,
found 2026-10-17. None combines all of what this project does: GPU-driven
compute culling, endless chunk streaming with a floating origin, a gust and
honami wind field with a local canopy simulation, trampling trails, and a far
ground that keeps the canopy's shading. Each covers a part.

## Closest in technique

### [2Retr0/GodotGrass](https://github.com/2Retr0/GodotGrass)

MIT, ~600 stars, the best-known one. Per-blade grass with MultiMesh
instancing, inspired by Ghost of Tsushima.

- Shading much like ours: base-to-tip colour, normals bent sideways so blades
  look rounded, blades seen edge-on stretched wider in view space, faked
  subsurface scattering (light vs view angle), ambient occlusion.
- Wind: scrolling Perlin noise for direction and strength, a simplex domain
  warp for jitter at the tips.
- LOD by tiles; the README says the switches are very visible.
- No streaming, no player interaction, no compute culling.

Most useful to compare our blade shading against.

### [Hexaquo grass rendering series](https://hexaquo.at/pages/grass-rendering-series-part-1-theory/)

Source: [git.hexaquo.at/karl/godot-grass](https://git.hexaquo.at/karl/godot-grass/)
(CC BY-SA). Four tutorial parts: theory, full-geometry blades, wind and
interaction, and
[LOD for infinite plains](https://hexaquo.at/pages/grass-rendering-series-part-4-level-of-detail-tricks-for-infinite-plains-of-grass-in-godot/).

- Follows the camera: detailed chunks nearby, impostors beyond.
- Blades go from 9 triangles down to 1 with distance, then flat planes that
  sample albedo in world space (matching the blade shader), with baked normals,
  procedural AO moved by the wind, and depth faked from the viewing angle.
- Alpha-blended fades between levels.

The idea is close to our far ground that keeps looking like grass; the
view-angle depth trick is worth a look.

## Plugins (hand-placed scenes, not endless fields)

- **[IcterusGames/SimpleGrassTextured](https://github.com/IcterusGames/SimpleGrassTextured)**:
  paint grass onto a StaticBody3D; interactive mode bends it around a mesh on
  the character. In the asset library, widely used.
- **[lgz4324/grass_painter](https://github.com/lgz4324/grass_painter)**:
  MIT, Godot 4.4+ (tested on 4.6), small. Painted regions, procedural blades up
  close, crossed cards far away, a global `grass_player_pos` that bends grass
  away from the player, a dry straw variant with little sway. Close to our
  handling of flowers and dryness, but not procedural over terrain.
- **[HungryProton/scatter](https://github.com/HungryProton/scatter)** (Proton
  Scatter): general scattering tool, often used for grass.
- **[Terrain3D](https://github.com/TokisanGames/Terrain3D)**: C++ clipmap
  terrain with a built-in foliage instancer. Terrain that has grass, not a
  grass system.

## Smaller items

- [ChaoticByte/godot-procedural-grass](https://remotebranch.eu/ChaoticByte/godot-procedural-grass):
  Godot 4.3, wind and translucency. Archived in 2025.
- [kyecedar/godot4.1-grass](https://github.com/kyecedar/godot4.1-grass): a
  grass field from GPUParticles3D.
- [Wandering Clipmap – Stylized Grass](https://godotshaders.com/shader/wandering-clipmap-stylized-grass/):
  stylized shader for grass particles that move with the camera.
- [Procedural Forest Demo](https://godotengine.org/asset-library/asset/edit/21945)
  (Godot 4.6): procedural terrain, wind-reactive foliage and grass. Only the
  asset library listing was checked, not the code.

## Outside Godot: GPU-driven grass

No Godot project found culls blades in a compute shader and draws them
indirectly. Godot gained `draw_list_draw_indirect` only in 4.4; exposing an
indirect-count draw is
[a proposal](https://github.com/godotengine/godot-proposals/issues/13652).
Closest equivalents elsewhere:

- [EricHu33/UnityGrassIndirectRenderingExample](https://github.com/EricHu33/UnityGrassIndirectRenderingExample):
  Unity, compute shader plus `DrawMeshInstancedIndirect`.
- [GPU-driven Interactive Realtime Grass](https://phuongpham7112.github.io/2024/08/22/interactive-grass/)
  (Phuong Pham): write-up of a GPU-driven grass with interaction.
