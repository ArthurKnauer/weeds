"""Makes assets/player/death.blend, the copy of death.blend the game imports (scenes/death.tscn
inherits it), with its textures packed in, since the blend finds them by relative paths that do not
hold in the project, and the eyes' glow wired into the material's emission (as export_death.py
did for the GLB).

    blender -b ~/Documents/assets/spooky/death.blend --python tools/pack_death.py [-- out.blend]

The source .blend is not saved. Then refresh Godot's import (see CLAUDE.md).
"""
import os
import sys

import bpy

MESH = "death"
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
    image.pack()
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
    path = os.path.abspath(argv[0] if argv else "assets/player/death.blend")
    add_emission()
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=path, copy=True)
    print(f"[pack] death -> {path}")


main()
