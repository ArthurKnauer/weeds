# Mob models

`skeleton.obj`: "Low poly skeleton" by Sandwich
(https://blendswap.com/profile/296231), from
https://blendswap.com/blend/15950, licensed CC-BY 4.0
(https://creativecommons.org/licenses/by/4.0/; license as declared by the
uploader on BlendSwap).

Changes: one of the three skeletons in the original `.blend`, scaled to
1.6 m tall, moved so the feet stand at the origin, triangulated and exported
as OBJ without materials (front −Y in Blender, +Z in Godot). The original has
no rig, no UVs and no textures, only a grey Diffuse material, which
`MobMesh.Material()` reproduces.
