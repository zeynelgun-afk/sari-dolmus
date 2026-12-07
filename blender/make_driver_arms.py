"""
Driver's forearms and hands for the cab view (Unity: Vehicle/DriverArms.cs).

Sources (both CC0, see docs/HAZIR_MODELLER.md): Quaternius "Universal Base Characters" male body and the
"Driving_Loop" clip of the "Universal Animation Library". The body is posed with the middle frame of Driving_Loop
(hands closed around a wheel rim), the pose is baked as the new rest pose, everything but the arms is deleted and a
shirt sleeve (an offset copy of the arm skin) covers the arm down to just above the wrist. Flat colours, no textures.

Output: an armature (the original 65-bone skeleton, only the arm bones carry weights) + one skinned mesh "DriverArms"
with the materials "Skin" and "Sleeve". Unity moves upperarm_l/r to the driver's shoulders and bends the arm with a
two-bone IK so the fists stay on the turning rim; the pose's finger curl is kept as is.

Usage:
  blender -b --factory-startup --python-exit-code 1 --python blender/make_driver_arms.py -- \
      --ubc <Superhero_Male_FullBody.fbx> --ual <UAL1_Standard.fbx> --out <DriverArms.fbx> [--blend <out.blend>]
"""
import os
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sdlib as sd  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
STAGE = os.path.join(REPO, "assets-staging")
UBC = sd.arg("--ubc", os.path.join(STAGE, "quaternius-universal-base-characters/extracted/Universal Base Characters[Standard]/Base Characters/Unity/Superhero_Male_FullBody.fbx"))
UAL = sd.arg("--ual", os.path.join(STAGE, "quaternius-universal-animation-library/extracted/Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx"))
OUT = sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/DriverArms.fbx"))
BLEND = sd.arg("--blend")

ARM_KEYS = ("upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb")
SLEEVE_OFFSET = 0.011    # shirt sleeve floats this far off the skin
CUFF = 0.05              # sleeve ends this far from the wrist joint
SKIN_KEEP = 0.10         # arm skin is kept only this close to the wrist (the rest is under the sleeve)

sd.reset()

# --- the driving pose (action only) ---
bpy.ops.import_scene.fbx(filepath=UAL)
drive = [a for a in bpy.data.actions if "Driving_Loop" in a.name][0]
drive.use_fake_user = True
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)

# --- the body ---
bpy.ops.import_scene.fbx(filepath=UBC)
arm = [o for o in bpy.data.objects if o.type == "ARMATURE"][0]
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
for o in meshes:
    if o.name.startswith("Eye"):           # eyes, eyebrows
        bpy.data.objects.remove(o, do_unlink=True)
body = [o for o in bpy.data.objects if o.type == "MESH"][0]

arm.animation_data_create()
arm.animation_data.action = drive
try:
    arm.animation_data.action_slot = drive.slots[0]
except Exception:
    pass
f0, f1 = drive.frame_range
bpy.context.scene.frame_set(int((f0 + f1) / 2))
bpy.context.view_layer.update()

# bake the posed mesh, then make the pose the rest pose
vl = bpy.context.view_layer
for o in bpy.context.scene.objects:
    o.select_set(False)
vl.objects.active = body
body.select_set(True)
mod = [m for m in body.modifiers if m.type == "ARMATURE"][0]
bpy.ops.object.modifier_apply(modifier=mod.name)
body.select_set(False)
vl.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode="POSE")
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode="OBJECT")
arm.animation_data_clear()

# world transforms into the data (the FBX brings object rotation/scale): unparent, apply, re-link
mw = body.matrix_world.copy()
body.parent = None
body.matrix_world = mw
for o in (arm, body):
    for x in bpy.context.scene.objects:
        x.select_set(False)
    vl.objects.active = o
    o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
body.parent = arm
m = body.modifiers.new("Armature", "ARMATURE")
m.object = arm

# --- keep the arms only ---
names = {g.index: g.name.lower() for g in body.vertex_groups}
bm = bmesh.new()
bm.from_mesh(body.data)
dl = bm.verts.layers.deform.active


def dominant(v):
    d = v[dl]
    if not d:
        return ""
    gi = max(d.keys(), key=lambda k: d[k])
    return names.get(gi, "")


def is_arm(v):
    n = dominant(v)
    return any(n.startswith(k) for k in ARM_KEYS)


drop = [f for f in bm.faces if not all(is_arm(v) for v in f.verts)]
bmesh.ops.delete(bm, geom=drop, context="FACES")
loose = [v for v in bm.verts if not v.link_faces]
bmesh.ops.delete(bm, geom=loose, context="VERTS")

wrist = {s: arm.matrix_world @ arm.data.bones["hand_" + s].head_local for s in ("l", "r")}


def wrist_dist(v):
    return min((v.co - w).length for w in wrist.values())


def on_hand(v):
    n = dominant(v)
    return not (n.startswith("upperarm") or n.startswith("lowerarm"))


# sleeve: offset copy of the upper arm + forearm skin, ending CUFF before the wrist
sleeve_src = [f for f in bm.faces if all(not on_hand(v) and wrist_dist(v) > CUFF for v in f.verts)]
dup = bmesh.ops.duplicate(bm, geom=sleeve_src)
new_faces = [g for g in dup["geom"] if isinstance(g, bmesh.types.BMFace)]
new_verts = [g for g in dup["geom"] if isinstance(g, bmesh.types.BMVert)]
bm.normal_update()
for v in new_verts:
    v.co += v.normal * SLEEVE_OFFSET
for f in new_faces:
    f.material_index = 1
# the skin under the sleeve is never seen: keep it only near the wrist
hidden = [f for f in bm.faces if f.material_index == 0 and all(not on_hand(v) and wrist_dist(v) > SKIN_KEEP for v in f.verts)]
bmesh.ops.delete(bm, geom=hidden, context="FACES")
loose = [v for v in bm.verts if not v.link_faces]
bmesh.ops.delete(bm, geom=loose, context="VERTS")
# (clearing the material list afterwards would reset every face to slot 0)
body.data.materials.clear()
body.data.materials.append(sd.mat("Skin", 0xc8946e, rough=0.6))
body.data.materials.append(sd.mat("Sleeve", 0xd7dfe8, rough=0.85))
bm.to_mesh(body.data)
bm.free()
body.name = "DriverArms"
body.data.name = "DriverArms"

tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
print("[make_driver_arms] tris", tris, "sleeve faces", sum(1 for p in body.data.polygons if p.material_index == 1))
for s in ("l", "r"):
    b = arm.data.bones
    print("[make_driver_arms] side", s, "shoulder", tuple(round(x, 3) for x in (arm.matrix_world @ b["upperarm_" + s].head_local)),
          "elbow", tuple(round(x, 3) for x in (arm.matrix_world @ b["lowerarm_" + s].head_local)),
          "wrist", tuple(round(x, 3) for x in (arm.matrix_world @ b["hand_" + s].head_local)))

if BLEND:
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)

for o in bpy.context.scene.objects:
    o.select_set(o in (arm, body))
os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=True,
    object_types={"ARMATURE", "MESH"},
    apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=False,     # experimental with armatures; Unity's bakeAxisConversion does the axis swap
    use_mesh_modifiers=False,
    mesh_smooth_type="FACE",
    add_leaf_bones=False,
    bake_anim=False,
    path_mode="AUTO",
)
print("[make_driver_arms] exported", OUT)
