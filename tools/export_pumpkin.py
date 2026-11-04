"""Exports the kickable pumpkin from pumpkin.blend to assets/pumpkin/pumpkin.glb.

    blender -b ~/Documents/assets/spooky/pumpkin/pumpkin.blend --python tools/export_pumpkin.py [-- out.glb]

Takes the mesh "Halloween Pumpkin" with its material, its centre moved to its
bounds' centre (scripts/Pumpkins.cs puts the sphere collider there), +Y up.
Of the maps in textures/ the albedo (already the material's) and the emissive
(the inside of the carving, wired into the emission at EMISSION_STRENGTH for
the export only; the .blend is not saved) are used, each scaled down from
4096 to TEXTURE_SIZE: the pumpkin is 0.3 m across
(drawn 4x larger in the game, PumpkinKicks.MeshScale). The normal, roughness,
metallic and AO maps are left out.
"""
import os
import sys

import bpy
from mathutils import Matrix, Vector

MESH = "Halloween Pumpkin"
EMISSION_STRENGTH = 2.0
TEXTURE_SIZE = 1024


def scaled(image, name):
    """A copy of <image> at TEXTURE_SIZE, saved as PNG in Blender's temp folder under <name>."""
    copy = image.copy()
    copy.name = name
    copy.scale(TEXTURE_SIZE, TEXTURE_SIZE)
    copy.filepath_raw = os.path.join(bpy.app.tempdir, f"{name}.png")
    copy.file_format = "PNG"
    copy.save()
    return copy


def material():
    """Scales the albedo down and wires the emissive map beside it into the emission."""
    mat = bpy.data.objects[MESH].material_slots[0].material
    tree = mat.node_tree
    base = next(n for n in tree.nodes if n.type == "TEX_IMAGE" and n.image)
    bsdf = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED")
    albedo_path = bpy.path.abspath(base.image.filepath)
    base.image = scaled(base.image, "pumpkin_albedo")
    emissive_path = albedo_path.replace("_albedo", "_emissive")
    node = tree.nodes.new("ShaderNodeTexImage")
    node.image = scaled(bpy.data.images.load(emissive_path), "pumpkin_emissive")
    tree.links.new(node.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = EMISSION_STRENGTH
    print(f"[export] albedo {albedo_path}, emission {emissive_path} x {EMISSION_STRENGTH}")


def centre():
    """Moves the mesh so its bounds' centre is its origin, at the scene origin."""
    obj = bpy.data.objects[MESH]
    corners = [Vector(c) for c in obj.bound_box]
    middle = sum(corners, Vector()) / 8
    obj.data.transform(Matrix.Translation(-middle))
    obj.location = (0.0, 0.0, 0.0)
    print(f"[export] size {tuple(round(v, 3) for v in obj.dimensions)} m")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    path = os.path.abspath(argv[0] if argv else "assets/pumpkin/pumpkin.glb")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    material()
    centre()
    for obj in bpy.context.view_layer.objects:
        obj.select_set(obj.name == MESH)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_materials="EXPORT",
        export_animations=False,
        export_normals=True,
        export_texcoords=True,
    )


main()
