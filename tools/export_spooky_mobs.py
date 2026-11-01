"""Export the four spooky mob models from spooky.blend as OBJs for Godot.

Run from the project root (Blender 5.2):

    blender -b /home/ak/Documents/assets/spooky/spooky.blend \
        -P tools/export_spooky_mobs.py -- [out_dir]

out_dir defaults to assets/mobs. Writes {skeleton,zombie,mummy,tree}.obj and
unpacks the shared atlas to halloween_atlas.png. The .blend is not saved.

Each mesh is the evaluated one (its Decimate modifier applied), moved so the
lowest vertex sits at height 0 and the hips (the tree: the trunk), the
bounding-box centre of the 10-30 % height band, sit on the vertical axis.
Exported triangulated with normals and UVs, no materials, forward -Z and up Y:
Blender's front (-Y) becomes +Z in Godot, the mob's walking direction.

Models: "Stylized Halloween Characters" by WillowBoxArt, CC BY 4.0
(see assets/mobs/LICENSE.md).
"""

import os
import sys

import bpy
from mathutils import Matrix, Vector

# Object in the .blend -> output name (MobKind order).
OBJECTS = [
    ("WBA_Skeleton_Body_GEO", "skeleton"),
    ("WBA_Zombie_Body_GEO", "zombie"),
    ("WBA_Mummy_Body_GEO", "mummy"),
    ("WBA_MonsterPlant_Body_GEO", "tree"),
]
ATLAS = "WBA_GradientAtlas_Halloween_v1.png"
ATLAS_OUT = "halloween_atlas.png"
# Height band (fraction of the height) whose XY bounding-box centre goes on the axis.
CENTRE_BAND = (0.1, 0.3)


def centring_offset(points):
    """Offset that puts the lowest point at z = 0 and the centre band on the z axis."""
    zmin = min(p.z for p in points)
    zmax = max(p.z for p in points)
    lo = zmin + CENTRE_BAND[0] * (zmax - zmin)
    hi = zmin + CENTRE_BAND[1] * (zmax - zmin)
    band = [p for p in points if lo <= p.z <= hi]
    cx = (min(p.x for p in band) + max(p.x for p in band)) / 2
    cy = (min(p.y for p in band) + max(p.y for p in band)) / 2
    return Vector((-cx, -cy, -zmin))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath(argv[0] if argv else "assets/mobs")
    os.makedirs(out_dir, exist_ok=True)

    depsgraph = bpy.context.evaluated_depsgraph_get()
    # A scene of its own, so only the exported object is in it.
    scene = bpy.data.scenes.new("mob_export")

    for obj_name, kind in OBJECTS:
        src = bpy.data.objects[obj_name]
        mesh = bpy.data.meshes.new_from_object(src.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
        mesh.transform(src.matrix_world)
        offset = centring_offset([v.co for v in mesh.vertices])
        mesh.transform(Matrix.Translation(offset))
        mesh.calc_loop_triangles()

        tmp = bpy.data.objects.new(kind, mesh)
        scene.collection.objects.link(tmp)
        path = os.path.join(out_dir, f"{kind}.obj")
        with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0], selected_objects=[tmp], active_object=tmp):
            bpy.ops.wm.obj_export(
                filepath=path,
                export_selected_objects=False,
                apply_modifiers=False,
                export_uv=True,
                export_normals=True,
                export_materials=False,
                export_triangulated_mesh=True,
                forward_axis="NEGATIVE_Z",
                up_axis="Y",
            )
        bb_min = Vector([min(v.co[i] for v in mesh.vertices) for i in range(3)])
        bb_max = Vector([max(v.co[i] for v in mesh.vertices) for i in range(3)])
        print(f"[export] {kind}: {len(mesh.loop_triangles)} triangles, offset {tuple(round(c, 4) for c in offset)}, "
              f"Blender AABB {tuple(round(c, 3) for c in bb_min)}..{tuple(round(c, 3) for c in bb_max)} -> {path}")
        scene.collection.objects.unlink(tmp)
        bpy.data.objects.remove(tmp)

    image = bpy.data.images[ATLAS]
    atlas_path = os.path.join(out_dir, ATLAS_OUT)
    with open(atlas_path, "wb") as f:
        f.write(image.packed_file.data)
    print(f"[export] atlas {image.size[0]}x{image.size[1]} -> {atlas_path}")


main()
