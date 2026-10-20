"""Bake six-way lit cloud cards from an OpenVDB cloud with Blender Cycles.

Run inside Blender (headless):

    blender -b --factory-startup --python tools/bake_cloud_cards.py -- \
        --vdb <file.vdb> --box x0,y0,z0,x1,y1,z1 --out <dir> [--res 512] ...

The box (VDB object space, metres, Y up) isolates one cloud from a field. The
camera looks at the cloud orthographically along the VDB's -Z axis, so the
card's right is +X and its up is +Y; card front (+Z) faces the viewer. One
render per sun direction: right, left, top, bottom, front, back (the sun
shining *from* that side), black world, transparent film. Each render is saved
as a float32 .npy (H, W, 4: linear RGB radiance per unit sun irradiance, and
alpha = 1 - transmittance); tools/pack_six_way.py packs them into textures.
"""

import argparse
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Euler, Vector

# Sun direction each render is lit from, in card space (x right, y up, z towards the viewer).
LIGHTS = {
    "right": (1, 0, 0),
    "left": (-1, 0, 0),
    "top": (0, 1, 0),
    "bottom": (0, -1, 0),
    "front": (0, 0, 1),
    "back": (0, 0, -1),
}

# Orthographic camera distance from the box centre (m): beyond any cloud field's extent.
CAMERA_DISTANCE = 500_000.0


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--vdb", required=True)
    p.add_argument("--box", required=True, help="x0,y0,z0,x1,y1,z1 in VDB space (m)")
    p.add_argument("--out", required=True)
    p.add_argument("--res", type=int, default=512, help="longest side (px)")
    p.add_argument("--samples", type=int, default=256)
    p.add_argument("--bounces", type=int, default=64, help="volume bounces (multiple scattering)")
    p.add_argument("--density", type=float, default=0.02, help="extinction per metre per unit grid density")
    p.add_argument("--anisotropy", type=float, default=0.6, help="Henyey-Greenstein g")
    p.add_argument("--oversample", type=float, default=2, help="cropped grid samples per source voxel")
    p.add_argument("--margin", type=float, default=0.04, help="frame margin, fraction of the box")
    p.add_argument("--lights", default=",".join(LIGHTS), help="subset of " + ",".join(LIGHTS))
    p.add_argument("--cpu", action="store_true")
    p.add_argument("--save-blend", help="save the set-up scene (sun from the front) to this .blend")
    p.add_argument("--blend-only", action="store_true",
                   help="save a .blend to look at (EEVEE, blue sky) without baking")
    return p.parse_args(argv)


def card_to_blender(v):
    # VDB space is Y up; Blender's import rotates the object +90 deg about X: (x, y, z) -> (x, -z, y).
    return Vector((v[0], -v[2], v[1]))


def setup_scene(a):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    cy = scene.cycles
    if not a.cpu:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = "HIP"
        prefs.get_devices()
        for d in prefs.devices:
            # The discrete GPU only: the iGPU and the CPU would slow it down.
            d.use = d.type == "HIP" and "Radeon RX" in d.name
        cy.device = "GPU"
    cy.samples = a.samples
    cy.use_denoising = True
    cy.max_bounces = a.bounces
    cy.volume_bounces = a.bounces
    cy.transparent_max_bounces = 8
    cy.diffuse_bounces = cy.glossy_bounces = cy.transmission_bounces = 0
    cy.sample_clamp_indirect = 0
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1

    world = bpy.data.worlds.new("black")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0
    scene.world = world
    return scene


def add_cloud(a, box):
    bpy.ops.object.volume_import(filepath=a.vdb)
    field = bpy.context.active_object
    field.rotation_euler = Euler((math.radians(90), 0, 0))  # what the import sets; explicit for the mapping below
    field.hide_render = field.hide_viewport = True
    field.data.grids.load()
    voxel = field.data.grids["density"].matrix_object.to_scale().x

    # Crop the field to the box: a dense grid resampled from it, `--oversample` samples
    # per source voxel. Masking in the shader instead leaves Cycles marching the whole
    # field: a cloud of a 100 km field took 50x longer.
    corners = [card_to_blender(Vector(box[:3])), card_to_blender(Vector(box[3:]))]
    lo = Vector([min(c[i] for c in corners) for i in range(3)])
    hi = Vector([max(c[i] for c in corners) for i in range(3)])
    ng = bpy.data.node_groups.new("crop", "GeometryNodeTree")
    ng.interface.new_socket("Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    info = ng.nodes.new("GeometryNodeObjectInfo")
    info.inputs["Object"].default_value = field
    info.transform_space = "RELATIVE"
    grid = ng.nodes.new("GeometryNodeGetNamedGrid")
    grid.data_type = "FLOAT"
    grid.inputs["Name"].default_value = "density"
    sample = ng.nodes.new("GeometryNodeSampleGrid")
    sample.data_type = "FLOAT"
    cube = ng.nodes.new("GeometryNodeVolumeCube")
    cube.inputs["Min"].default_value = lo
    cube.inputs["Max"].default_value = hi
    for axis, n in zip("XYZ", hi - lo):
        cube.inputs["Resolution " + axis].default_value = max(2, math.ceil(n / voxel * a.oversample))
    mat = bpy.data.materials.new("cloud")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    vol = nt.nodes.new("ShaderNodeVolumePrincipled")
    vol.inputs["Color"].default_value = (1, 1, 1, 1)
    vol.inputs["Anisotropy"].default_value = a.anisotropy
    vol.inputs["Absorption Color"].default_value = (0, 0, 0, 1)
    vol.inputs["Density"].default_value = a.density  # times the "density" grid
    nt.links.new(vol.outputs[0], out.inputs["Volume"])
    mat.cycles.volume_interpolation = "CUBIC"

    set_mat = ng.nodes.new("GeometryNodeSetMaterial")
    set_mat.inputs["Material"].default_value = mat
    out_node = ng.nodes.new("NodeGroupOutput")
    ng.links.new(info.outputs["Geometry"], grid.inputs["Volume"])
    ng.links.new(grid.outputs["Grid"], sample.inputs["Grid"])
    ng.links.new(sample.outputs["Value"], cube.inputs["Density"])
    ng.links.new(cube.outputs["Volume"], set_mat.inputs["Geometry"])
    ng.links.new(set_mat.outputs["Geometry"], out_node.inputs[0])
    ob = bpy.data.objects.new("cloud", bpy.data.meshes.new("cloud"))
    bpy.context.scene.collection.objects.link(ob)
    ob.modifiers.new("crop", "NODES").node_group = ng
    return ob


def add_camera(a, scene, box):
    lo, hi = Vector(box[:3]), Vector(box[3:])
    size = hi - lo
    center = (lo + hi) / 2
    w, h = size.x * (1 + 2 * a.margin), size.y * (1 + 2 * a.margin)
    cam_data = bpy.data.cameras.new("card")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = max(w, h)
    # The camera stands outside the whole VDB and its far clip reaches past it: Cycles
    # renders nothing of a volume whose bounds the clip range cuts (the box masks
    # one cloud of a field that is far larger).
    cam_data.clip_start = 1
    cam_data.clip_end = 2 * CAMERA_DISTANCE
    cam = bpy.data.objects.new("card", cam_data)
    scene.collection.objects.link(cam)
    # Looks along card -Z, from in front of the box.
    cam.location = card_to_blender(center + Vector((0, 0, CAMERA_DISTANCE)))
    cam.rotation_euler = card_to_blender(Vector((0, 0, 1))).to_track_quat("Z", "Y").to_euler()
    scene.camera = cam
    if w >= h:
        scene.render.resolution_x = a.res
        scene.render.resolution_y = max(1, round(a.res * h / w))
    else:
        scene.render.resolution_y = a.res
        scene.render.resolution_x = max(1, round(a.res * w / h))
    scene.render.resolution_percentage = 100
    return (w, h)


def add_sun(scene):
    data = bpy.data.lights.new("sun", "SUN")
    data.energy = 1.0  # irradiance 1 W/m^2: renders are radiance per unit sun irradiance
    data.angle = math.radians(0.53)
    sun = bpy.data.objects.new("sun", data)
    scene.collection.objects.link(sun)
    return sun


def render(scene, path):
    scene.render.image_settings.file_format = "OPEN_EXR"
    scene.render.image_settings.color_depth = "32"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4)
    bpy.data.images.remove(img)
    os.remove(path)
    return px[::-1]  # Blender's rows run bottom-up


def main():
    a = parse_args()
    box = [float(v) for v in a.box.split(",")]
    os.makedirs(a.out, exist_ok=True)
    scene = setup_scene(a)
    add_cloud(a, box)
    extent = add_camera(a, scene, box)
    sun = add_sun(scene)
    if a.blend_only:
        # A scene to look at: EEVEE (it renders VDBs on any build) and a blue sky.
        scene.render.engine = "BLENDER_EEVEE"
        scene.render.film_transparent = False
        ev = scene.eevee
        ev.volumetric_start = scene.camera.data.clip_start
        ev.volumetric_end = scene.camera.data.clip_end  # the default ends at 100 m
        ev.volumetric_tile_size = "2"
        ev.volumetric_samples = 128
        ev.use_volumetric_shadows = True
        ev.volumetric_shadow_samples = 64
        bg = scene.world.node_tree.nodes["Background"]
        bg.inputs["Color"].default_value = (0.25, 0.4, 0.65, 1)
        bg.inputs["Strength"].default_value = 0.3
        sun.data.energy = 10  # EEVEE scatters once: no multiple-scattering glow
    if a.save_blend:
        sun.rotation_euler = card_to_blender(Vector(LIGHTS["front"])).to_track_quat("Z", "Y").to_euler()
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(a.save_blend))
        if a.blend_only:
            return
    for name in a.lights.split(","):
        # A sun shining from `name` travels the other way; Blender suns point along their -Z.
        from_dir = card_to_blender(Vector(LIGHTS[name]))
        sun.rotation_euler = from_dir.to_track_quat("Z", "Y").to_euler()
        px = render(scene, os.path.join(a.out, name + ".exr"))
        np.save(os.path.join(a.out, name + ".npy"), px)
        print(f"BAKED {name}: max {px[..., :3].max():.3f} mean alpha {px[..., 3].mean():.3f}")
    with open(os.path.join(a.out, "bake.txt"), "w") as f:
        f.write(f"vdb {a.vdb}\nbox {a.box}\nextent_m {extent[0]:.0f} {extent[1]:.0f}\n"
                f"samples {a.samples}\nbounces {a.bounces}\ndensity {a.density}\nanisotropy {a.anisotropy}\n")


main()
