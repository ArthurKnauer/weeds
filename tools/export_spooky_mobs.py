"""Export the four spooky mob models from spooky.blend as OBJs for Godot.

Run from the project root (Blender 5.2):

    blender -b /home/ak/Documents/assets/spooky/spooky.blend \
        -P tools/export_spooky_mobs.py -- [out_dir]

out_dir defaults to assets/mobs. Writes {skeleton,zombie,mummy,tree}.obj,
skeleton.glb (the skeleton rigged) and unpacks the shared atlas to
halloween_atlas.png. The .blend is not saved.

The skeleton comes from skeleton_rig.blend beside spooky.blend when it is
there: its mesh (edited by hand), weights (painted) and six bones, as they are.
The zombie comes from zoomie.blend the same way (the skeleton's rig on the
zombie's body) and is written as zombie.glb too.
Without it the rig is computed (build_rig: SKELETON_BONES, skeleton_weights);
tools/make_skeleton_rig_blend.py writes that computed rig as skeleton_rig.blend,
the file to paint.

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

import bmesh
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
# The rigged kinds' painted rigs, beside spooky.blend (painted_rig_path): kind -> (file, armature, mesh).
# The zombie (zoomie.blend) has the skeleton's rig, its six bones where the skeleton's are.
PAINTED_RIGS = {
    "skeleton": ("skeleton_rig.blend", "skeleton_rig", "skeleton"),
    "zombie": ("zoomie.blend", "rig", "zoomie"),
}
PAINTED_RIG = PAINTED_RIGS["skeleton"][0]  # make_skeleton_rig_blend.py writes this one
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


# The skeleton's rig: bone -> (head, tail, parent), in the exported mesh's frame
# (Blender: z up, front -Y, its left +X), measured on the mesh: hips at
# (+-0.09, 0.48), shoulders at (+-0.20, 0.76), the neck at 0.85 (Godot y).
# One bone per part, all children of the torso; the game animates them
# procedurally about their heads (scripts/MobRig.cs reads the heads as pivots).
SKELETON_BONES = {
    "torso": ((0.0, 0.02, 0.50), (0.0, 0.0, 0.85), None),
    "head": ((0.0, 0.0, 0.85), (0.0, 0.0, 1.43), "torso"),
    "arm.L": ((0.20, 0.02, 0.76), (0.67, 0.02, 0.76), "torso"),
    "arm.R": ((-0.20, 0.02, 0.76), (-0.65, 0.02, 0.76), "torso"),
    "leg.L": ((0.09, 0.01, 0.48), (0.12, 0.0, 0.0), "torso"),
    "leg.R": ((-0.09, 0.01, 0.48), (-0.12, 0.0, 0.0), "torso"),
}
# Weight ramps (m, native size): the arm takes over from the ribs between these
# distances from the middle (above ARM_BELOW), a leg from the pelvis below these heights.
ARM_RAMP = (0.17, 0.24)
ARM_BELOW = (0.58, 0.64)
LEG_RAMP = (0.52, 0.44)


def smoothstep(edge0, edge1, x):
    t = min(1.0, max(0.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def skeleton_weights(mesh):
    """Per vertex {bone: weight}: the head is its own island (rigid), the body
    blends ribs into the arms at the shoulders and the pelvis into the legs at the hips."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    # The island holding the highest vertex is the skull.
    top = max(bm.verts, key=lambda v: v.co.z)
    head, todo = {top.index}, [top]
    while todo:
        for e in todo.pop().link_edges:
            o = e.other_vert(e.verts[0]) if e.verts[0].index in head else e.verts[0]
            if o.index not in head:
                head.add(o.index)
                todo.append(o)
    bm.free()
    weights = []
    for v in mesh.vertices:
        x, z = v.co.x, v.co.z
        if v.index in head:
            weights.append({"head": 1.0})
            continue
        side = "L" if x > 0 else "R"
        arm = smoothstep(*ARM_RAMP, abs(x)) * smoothstep(*ARM_BELOW, z)
        leg = smoothstep(*LEG_RAMP, z)
        w = {"torso": max(0.0, 1.0 - arm - leg)}
        if arm > 0:
            w["arm." + side] = arm
        if leg > 0:
            w["leg." + side] = leg
        weights.append(w)
    return weights


def build_rig(mesh):
    """A copy of mesh parented to a 6-bone armature (SKELETON_BONES, weights from
    skeleton_weights), linked into the context's own scene (edit mode needs its
    view layer): (rig, body). The computed rig, which skeleton_rig.blend starts from."""
    home = bpy.context.scene.collection
    view_layer = bpy.context.view_layer
    arm_data = bpy.data.armatures.new("skeleton_rig")
    rig = bpy.data.objects.new("skeleton_rig", arm_data)
    body = bpy.data.objects.new("skeleton", mesh.copy())
    home.objects.link(rig)
    home.objects.link(body)
    view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (head, tail, parent) in SKELETON_BONES.items():
        bone = arm_data.edit_bones.new(name)
        bone.head, bone.tail = Vector(head), Vector(tail)
        if parent:
            bone.parent = arm_data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    for name in SKELETON_BONES:
        body.vertex_groups.new(name=name)
    for i, w in enumerate(skeleton_weights(body.data)):
        for name, weight in w.items():
            body.vertex_groups[name].add([i], weight, "REPLACE")
    body.parent = rig
    body.modifiers.new("rig", "ARMATURE").object = rig
    return rig, body


def load_painted_rig(path, rig_name="skeleton_rig", body_name="skeleton"):
    """The rig and body of a painted rig file (skeleton_rig.blend: weight painted, its mesh edited
    too), appended and linked into the context's own scene: (rig, body)."""
    with bpy.data.libraries.load(path) as (data_from, data_to):
        missing = {body_name, rig_name} - set(data_from.objects)
        if missing:
            raise RuntimeError(f"{path} lacks the objects {sorted(missing)}")
        data_to.objects = [rig_name, body_name]
    rig, body = data_to.objects
    for obj in (rig, body):
        bpy.context.scene.collection.objects.link(obj)
    bones = {b.name for b in rig.data.bones}
    if bones != set(SKELETON_BONES):
        raise RuntimeError(f"{path}: the rig's bones {sorted(bones)} aren't {sorted(SKELETON_BONES)}")
    return rig, body


def export_rig(rig, body, path):
    """Writes the rig and its body as a GLB: Godot reads the skin's weights and
    the bone heads, the mesh stays in its rest (T) pose. Exported with only the
    two selected (the glTF exporter needs the scene's view layer), then removed."""
    view_layer = bpy.context.view_layer
    for obj in view_layer.objects:
        obj.select_set(False)
    rig.select_set(True)
    body.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_materials="NONE",
        export_animations=False,
        export_skins=True,
        export_normals=True,
        export_texcoords=True,
    )
    bpy.data.objects.remove(body)
    bpy.data.objects.remove(rig)
    print(f"[export] rig: {len(SKELETON_BONES)} bones -> {path}")


def painted_rig_path(kind="skeleton"):
    """The kind's painted rig file beside the opened .blend (PAINTED_RIGS), or None for an unrigged kind."""
    if kind not in PAINTED_RIGS:
        return None
    return os.path.join(os.path.dirname(bpy.data.filepath), PAINTED_RIGS[kind][0])


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath(argv[0] if argv else "assets/mobs")
    os.makedirs(out_dir, exist_ok=True)

    depsgraph = bpy.context.evaluated_depsgraph_get()
    # A scene of its own, so only the exported object is in it.
    scene = bpy.data.scenes.new("mob_export")

    for obj_name, kind in OBJECTS:
        rig = body = None
        painted = painted_rig_path(kind)
        if painted and os.path.exists(painted):
            # The painted rig is the mob: its mesh as it is (already centred, and
            # moving it would part it from its bones), weights and bones.
            _, rig_name, body_name = PAINTED_RIGS[kind]
            rig, body = load_painted_rig(painted, rig_name, body_name)
            mesh = body.data.copy()
            # Feet on the ground: the rig with its body lowered so the lowest vertex sits at 0 (the skeleton's
            # already does; the zombie's stood 4 mm up). Moving the armature keeps the mesh on its bones.
            zmin = min(v.co.z for v in mesh.vertices)
            offset = Vector((0.0, 0.0, -zmin))
            if abs(zmin) > 1e-6:
                rig.location.z -= zmin
                mesh.transform(Matrix.Translation(offset))
            print(f"[export] {kind} from {painted}")
        else:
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
        if kind == "skeleton" and rig is None:
            rig, body = build_rig(mesh)
        if rig is not None:
            export_rig(rig, body, os.path.join(out_dir, f"{kind}.glb"))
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


if __name__ == "__main__":  # Blender's -P runs it as __main__; make_skeleton_rig_blend.py imports it
    main()
