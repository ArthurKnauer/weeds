"""Render the exported mob OBJs with the atlas, to check the UVs survived the export.

Run from the project root (Blender 5.2):

    blender -b --factory-startup -P tools/render_spooky_mobs.py -- <out_dir> [mobs_dir]

mobs_dir defaults to assets/mobs. Writes <kind>-front.png and <kind>-back.png
(front: the mob's +Z in Godot, back: three-quarter from behind) per OBJ into
out_dir. Workbench, flat studio light, texture colours, so smeared UVs show.
"""

import math
import os
import sys

import bpy
from mathutils import Vector

KINDS = ["skeleton", "zombie", "mummy", "tree"]
ATLAS = "halloween_atlas.png"


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    out_dir = os.path.abspath(argv[0])
    mobs_dir = os.path.abspath(argv[1] if len(argv) > 1 else "assets/mobs")
    os.makedirs(out_dir, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.show_object_outline = False
    scene.render.resolution_x = 800
    scene.render.resolution_y = 800
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("w")
    scene.world = world

    image = bpy.data.images.load(os.path.join(mobs_dir, ATLAS))
    mat = bpy.data.materials.new("atlas")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    bsdf = nodes.get("Principled BSDF")
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nodes.active = tex

    cam_data = bpy.data.cameras.new("cam")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    for kind in KINDS:
        # Same axes as the export, so Blender's -Y is the front again.
        bpy.ops.wm.obj_import(filepath=os.path.join(mobs_dir, f"{kind}.obj"), forward_axis="NEGATIVE_Z", up_axis="Y")
        obj = bpy.context.selected_objects[0]
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        height = max(c.z for c in corners)
        width = max(max(c.x for c in corners) - min(c.x for c in corners), max(c.y for c in corners) - min(c.y for c in corners))
        cam_data.ortho_scale = 1.15 * max(height, width)
        target = Vector((0, 0, height / 2))
        for view, yaw in (("front", 0.0), ("back", 150.0)):
            # yaw 0: the camera stands on -Y (the front) looking at the mob.
            a = math.radians(yaw)
            direction = Vector((math.sin(a), -math.cos(a), 0.25)).normalized()
            cam.location = target + direction * 10.0
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            scene.render.filepath = os.path.join(out_dir, f"{kind}-{view}.png")
            bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(obj)


main()
