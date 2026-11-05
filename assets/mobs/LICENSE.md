# Mob models

`skeleton.obj`, `zombie.obj`, `mummy.obj` and
`halloween_atlas.png`: from "Stylized Halloween Characters" by WillowBoxArt
(https://sketchfab.com/willowboxart), published 2026-10-24 at
https://sketchfab.com/3d-models/stylized-halloween-characters-540bb115e7444148a17f04c3a012d49a,
licensed CC Attribution 4.0 (http://creativecommons.org/licenses/by/4.0/).

Changes: the three body meshes (`WBA_Skeleton_Body_GEO`, `WBA_Zombie_Body_GEO`,
`WBA_Mummy_Body_GEO`; the tree's, `WBA_MonsterPlant_Body_GEO`, went on 2026-11-05) reduced with a Decimate
modifier to about 1.4–1.7k triangles each, moved by a few centimetres so the
feet stand at the origin and the hips sit on the
vertical axis, triangulated and exported as OBJ without materials (front −Y in
Blender, +Z in Godot) by `tools/export_spooky_mobs.py`. The gradient atlas
`WBA_GradientAtlas_Halloween_v1.png` is unchanged, renamed
`halloween_atlas.png`.
