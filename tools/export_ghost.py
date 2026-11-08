"""Exports the ghost mob's mesh from ghost.blend to assets/ghost/ghost.glb.

    blender -b ~/Documents/assets/spooky/ghost/ghost.blend --python tools/export_ghost.py [-- out.glb]

Takes the mesh "target" alone, turned a quarter about Blender's Z: its face, originally -Y,
ends up along -X in the exported mesh (scripts/Ghosts.cs accounts for that), with +Y up.
Its centre moves to its bounds' centre (it flies and turns about there), without a material: the blend's image paths
are relative, so the game builds the material from T_Ghost2.png (copied beside the glb as ghost.png,
scaled to TEXTURE_SIZE, grayscale): opaque, on black, which the additive material leaves out.
"""
import math
import os
import sys

import bpy
import numpy
from mathutils import Matrix, Vector

MESH = "target"
TEXTURE = "T_Ghost2.png"
TEXTURE_SIZE = 1024


def centre():
    obj = bpy.data.objects[MESH]
    # Keep the existing export orientation: Blender's -Y face becomes -X, also -X in Godot.
    obj.data.transform(Matrix.Rotation(-math.pi / 2, 4, "Z"))
    corners = [Vector(c) for c in obj.bound_box]
    middle = sum(corners, Vector()) / 8
    obj.data.transform(Matrix.Translation(-middle))
    obj.location = (0.0, 0.0, 0.0)
    print(f"[export] size {tuple(round(v, 3) for v in obj.dimensions)} m (Blender X Y Z, after the turn)")


def texture(blend_dir, out_dir):
    """TEXTURE scaled to TEXTURE_SIZE and turned grayscale (its luminance; the alpha kept): the
    game draws the ghost additive, a pale glow."""
    image = bpy.data.images.load(os.path.join(blend_dir, TEXTURE))
    image.scale(TEXTURE_SIZE, TEXTURE_SIZE)
    pixels = numpy.empty(len(image.pixels), dtype=numpy.float32)
    image.pixels.foreach_get(pixels)
    rgba = pixels.reshape(-1, 4)
    grey = rgba[:, 0] * 0.2126 + rgba[:, 1] * 0.7152 + rgba[:, 2] * 0.0722
    rgba[:, 0] = rgba[:, 1] = rgba[:, 2] = grey
    image.pixels.foreach_set(pixels)
    image.filepath_raw = os.path.join(out_dir, "ghost.png")
    image.file_format = "PNG"
    image.save()
    print(f"[export] texture {image.filepath_raw} ({TEXTURE_SIZE}²)")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    path = os.path.abspath(argv[0] if argv else "assets/ghost/ghost.glb")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    centre()
    texture(os.path.dirname(bpy.data.filepath), os.path.dirname(path))
    for obj in bpy.context.view_layer.objects:
        obj.select_set(obj.name == MESH)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_materials="NONE",
        export_animations=False,
        export_normals=True,
        export_texcoords=True,
    )


main()
