"""Write skeleton_rig.blend, the skeleton's rig to weight paint, from spooky.blend.

Run from the project root (Blender 5.2):

    blender -b /home/ak/Documents/assets/spooky/spooky.blend \
        -P tools/make_skeleton_rig_blend.py

The skeleton mesh as tools/export_spooky_mobs.py makes it (its Decimate applied,
centred), parented to the six-bone rig with the computed weights as vertex
groups and the atlas material, alone in a new file beside spooky.blend. Once it
is there the export takes the skeleton from it, as painted. It never overwrites
the file (that would lose the painting): delete it first to start over.
spooky.blend is not saved.
"""

import os
import sys

import bpy
from mathutils import Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import export_spooky_mobs as export  # noqa: E402

out = export.painted_rig_path()
if os.path.exists(out):
    raise SystemExit(f"{out} exists; it holds the painting: delete it to start over")

depsgraph = bpy.context.evaluated_depsgraph_get()
src = bpy.data.objects["WBA_Skeleton_Body_GEO"]
mesh = bpy.data.meshes.new_from_object(src.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
mesh.transform(src.matrix_world)
mesh.transform(Matrix.Translation(export.centring_offset([v.co for v in mesh.vertices])))
material = src.material_slots[0].material if src.material_slots else None

# Alone in the file: everything else goes (only in memory; spooky.blend isn't saved).
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj)
rig, body = export.build_rig(mesh)
if material and not body.data.materials:
    body.data.materials.append(material)
rig.show_in_front = True
for obj in bpy.context.view_layer.objects:
    obj.select_set(False)
rig.select_set(True)
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.wm.save_as_mainfile(filepath=out, copy=True)
print(f"[rig] {len(mesh.vertices)} vertices, {len(body.vertex_groups)} groups -> {out}")
