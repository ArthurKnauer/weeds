"""Exports the player's body, Death, from death.blend to assets/player/death.glb.

    blender -b ~/Documents/assets/spooky/death.blend --python tools/export_death.py [-- out.glb]

Takes the mesh "death" and its armature "metarig" (bones Torso.0-2, Head.0-3,
Weapon, Weapon.tip; scripts/DeathRig.cs and PlayerAvatar.cs name them) as they
are, with the material and its texture (death.png, embedded), +Y up: Blender's
front (-Y) becomes Godot's +Z. An emission map beside the texture
(death_emissive.png, white where it glows: the eyes) is multiplied with the
texture, so the eyes glow their own yellow, and wired into the material's
emission for the export only (the .blend is not saved), at EMISSION_STRENGTH.
The mesh stays in its rest pose; Godot scales it (DeathRig.Scale).
"""
import os
import sys

import bpy

MESH, RIG = "death", "metarig"
EMISSION_STRENGTH = 4.0


def glow_image(base, mask):
    """The emission map: the texture's own colours where the mask is white (the eyes glow
    their yellow), black elsewhere. Saved to Blender's temp folder under the mask's name, so
    Godot extracts it as death_death_emissive.png."""
    if tuple(base.size) != tuple(mask.size):
        raise RuntimeError(f"{mask.filepath} is {tuple(mask.size)}, the texture {tuple(base.size)}")
    colour, weight = list(base.pixels), list(mask.pixels)
    glow = [0.0] * len(colour)
    for i in range(0, len(colour), 4):
        w = weight[i]  # the mask is grey: its red
        glow[i:i + 3] = (colour[i] * w, colour[i + 1] * w, colour[i + 2] * w)
        glow[i + 3] = 1.0
    image = bpy.data.images.new("death_emissive", base.size[0], base.size[1])
    image.pixels = glow
    image.filepath_raw = os.path.join(bpy.app.tempdir, "death_emissive.png")
    image.file_format = "PNG"
    image.save()
    return image


def add_emission():
    """Wires <texture>_emissive.png, if there is one, into each material's emission."""
    for slot in bpy.data.objects[MESH].material_slots:
        tree = slot.material.node_tree
        base = next((n for n in tree.nodes if n.type == "TEX_IMAGE" and n.image), None)
        bsdf = next((n for n in tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if base is None or bsdf is None:
            continue
        stem, ext = os.path.splitext(bpy.path.abspath(base.image.filepath))
        emissive = f"{stem}_emissive{ext}"
        if not os.path.exists(emissive):
            continue
        node = tree.nodes.new("ShaderNodeTexImage")
        node.image = glow_image(base.image, bpy.data.images.load(emissive))
        node.interpolation = base.interpolation
        tree.links.new(node.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = EMISSION_STRENGTH
        print(f"[export] emission: {emissive} x {EMISSION_STRENGTH}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    path = os.path.abspath(argv[0] if argv else "assets/player/death.glb")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    add_emission()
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
