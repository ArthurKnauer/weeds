"""Exports the player's body, Death, from death.blend to assets/player/death.glb.

    blender -b ~/Documents/assets/spooky/death.blend --python tools/export_death.py [-- out.glb]

Takes the mesh "death" and its armature "metarig" (bones Torso.0-2, Head.0-3,
Weapon; scripts/DeathRig.cs names them) as they are, with the material and its
texture (death.png, embedded), +Y up: Blender's front (-Y) becomes Godot's +Z.
The mesh stays in its rest pose; Godot scales it (DeathRig.Scale).
"""
import os
import sys

import bpy

MESH, RIG = "death", "metarig"


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    path = os.path.abspath(argv[0] if argv else "assets/player/death.glb")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for obj in bpy.context.view_layer.objects:
        obj.select_set(obj.name in (MESH, RIG))
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_materials="EXPORT",
        export_animations=False,
        export_skins=True,
        export_normals=True,
        export_texcoords=True,
    )
    print(f"[export] death -> {path}")


main()
