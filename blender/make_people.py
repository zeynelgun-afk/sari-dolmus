"""
Pedestrians near the camera (People/Person.cs): five Quaternius CC0 characters (Poly Pizza "Man", "Man in Suit", "Woman",
"Woman Casual", "Woman in Dress"; source and licence in docs/HAZIR_MODELLER.md, files in assets-staging/, not in git)
baked into static poses: 8 frames of their walk cycle (<Name>_W0 … _W7) and one idle pose (<Name>_Idle). Unity swaps
the mesh by the walker's gait phase, so no skinning or Animator runs (119 walkers). Scaled to 1.75 m, feet at z = 0,
facing +y (Unity forward). Materials are colour roles that Person paints per person:
    PSkin PHair PDark PShirt PTop PPants PShoes PDress PDetail

    blender -b --factory-startup --python-exit-code 1 --python blender/make_people.py -- [--out <fbx>] [--blend <blend>]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
SRC = os.path.join(REPO, "assets-staging", "polypizza-quaternius-humans")
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/People.fbx")))
BLEND = sd.arg("--blend")
FRAMES = 8

MODELS = [   # name, file, walk action, idle action, material → role
    ("Man", "HMnuH5geEG_Man.glb", "Man_Walk", "Man_Idle",
     {"Skin": "PSkin", "Hair": "PHair", "Eyes": "PDark", "Shirt": "PShirt", "Pants": "PPants", "Socks": "PShoes"}),
    ("ManSuit", "mQnGoME1ez_Man_in_Suit.glb", "Man_Walk", "Man_Idle",
     {"Skin": "PSkin", "Hair": "PHair", "Eyes": "PDark", "Shirt": "PTop", "Details": "PShirt", "Pants": "PPants", "TieTexture": "PDetail"}),
    ("Woman", "AQsd9ngvKU_Woman.glb", "Female_Walk", "Female_Idle",
     {"Skin": "PSkin", "Hair": "PHair", "HairBase": "PHair", "Eyebrows": "PHair", "Eyes": "PDark", "Jacket": "PTop",
      "LightJacket": "PTop", "Shirt": "PShirt", "Pants": "PPants", "Shoes": "PShoes"}),
    ("WomanCasual", "jpKRgGDxhk_Woman_Casual.glb", "Female_Walk", "Female_Idle",
     {"Skin": "PSkin", "Hair": "PHair", "HairBase": "PHair", "Eyes": "PDark", "Shirt": "PShirt", "Pants": "PPants", "Shoes": "PShoes", "Socks": "PShoes"}),
    ("WomanDress", "zMyPlQXBzq_Woman_in_Dress.glb", "Female_Walk", "Female_Idle",
     {"Skin": "PSkin", "Hair": "PHair", "Eyes": "PDark", "Dress": "PDress", "Shoes": "PShoes"}),
]

sd.reset()
ROLES = {r: sd.mat(r, c, .6) for r, c in (("PSkin", 0xD9A57A), ("PHair", 0x2A1D14), ("PDark", 0x1A1410), ("PShirt", 0xFFFFFF),
                                          ("PTop", 0x2F3B4C), ("PPants", 0x23262B), ("PShoes", 0x1E1C1A), ("PDress", 0x7A1F3D),
                                          ("PDetail", 0x8A2A2A))}
done = []


def bake(name, file, walk, idle, roles):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, file))
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == "ARMATURE")
    meshes = [o for o in new if o.type == "MESH" and any(m.type == "ARMATURE" for m in o.modifiers)]   # not the stray icosphere
    acts = {a.name.split("|")[-1]: a for a in bpy.data.actions}
    sc = bpy.context.scene
    arm.animation_data_create()

    def pose_mesh(action, frame, fix=None):
        arm.animation_data.action = action
        sc.frame_set(int(round(frame)), subframe=frame - int(round(frame)))
        if fix:   # edit the evaluated pose: drop the action (the pose stays) and adjust bones
            arm.animation_data.action = None
            fix()
            bpy.context.view_layer.update()
        dg = bpy.context.evaluated_depsgraph_get()
        parts = []
        for o in meshes:
            me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=False, depsgraph=dg)
            me.transform(o.matrix_world)
            parts.append((me, [m.name if m else "" for m in o.data.materials]))
        return parts

    def finish(parts, oname, xf):
        # one mesh, materials merged into colour roles
        import bmesh
        bm = bmesh.new(); role_of = []
        for me, mnames in parts:
            off = len(role_of)
            role_of.extend(roles.get(n.split(".")[0], "PDetail") for n in mnames)
            for p in me.polygons:
                p.material_index += off
            bm.from_mesh(me)
            bpy.data.meshes.remove(me)
        uniq = sorted(set(role_of), key=list(ROLES).index)
        for f in bm.faces:
            f.material_index = uniq.index(role_of[f.material_index]) if f.material_index < len(role_of) else 0
            f.smooth = True
        bm.transform(xf)
        me = bpy.data.meshes.new(oname)
        for r in uniq:   # materials first: assigning them after to_mesh would reset every face to slot 0
            me.materials.append(ROLES[r])
        bm.to_mesh(me); bm.free()
        o = bpy.data.objects.new(oname, me); sc.collection.objects.link(o)
        return o

    def mirror_left_arm():
        # Quaternius "Female_Idle" holds the right arm straight out in front for the whole clip (a gesture, not a
        # rest): in the game a waiting woman stood pointing at the street and, stepping up in the boarding queue,
        # looked like she raised and lowered her arm every step (2026-12-07). The right arm takes the left arm's
        # relaxed pose mirrored across the body (armature space, corrected by the rest poses: the rig's L/R chains
        # are not exact mirrors).
        S = Matrix.Diagonal((-1, 1, 1, 1))
        chain = ["Shoulder", "UpperArm", "LowerArm", "Palm", "MiddleHand", "Fingers", "Thumb1", "Thumb2"]
        for b in chain:   # parents first
            l, r = arm.pose.bones.get(b + ".L"), arm.pose.bones.get(b + ".R")
            if l is None or r is None:
                continue
            c = (S @ l.bone.matrix_local @ S).inverted() @ r.bone.matrix_local
            r.matrix = S @ l.matrix @ S @ c
            bpy.context.view_layer.update()

    # normalise: 1.75 m tall, feet on the ground, facing +y (glTF characters face -y after import)
    ip = pose_mesh(acts[idle], acts[idle].frame_range[0], mirror_left_arm if idle == "Female_Idle" else None)
    hands = [arm.matrix_world @ arm.pose.bones[h].head for h in ("MiddleHand.L", "MiddleHand.R") if h in arm.pose.bones]
    if len(hands) == 2:
        print(f"[make_people] {name} idle hands L ({hands[0].x:.2f}, {hands[0].y:.2f}, {hands[0].z:.2f}) R ({hands[1].x:.2f}, {hands[1].y:.2f}, {hands[1].z:.2f})")
    lo = min(v.co.z for me, _ in ip for v in me.vertices); hi = max(v.co.z for me, _ in ip for v in me.vertices)
    s = 1.75 / (hi - lo)
    xf = Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Scale(s, 4) @ Matrix.Translation((0, 0, -lo))
    finish(ip, name + "_Idle", xf)
    a = acts[walk]; f0, f1 = a.frame_range
    for k in range(FRAMES):
        finish(pose_mesh(a, f0 + (f1 - f0) * k / FRAMES), f"{name}_W{k}", xf)
    for o in new:
        bpy.data.objects.remove(o, do_unlink=True)
    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)
    done.append((name, round(hi - lo, 2), round(s, 3)))


for m in MODELS:
    bake(*m)
for o in bpy.context.scene.objects:
    if o.type == "MESH":
        print(f"[make_people] {o.name}: {sum(len(p.vertices) - 2 for p in o.data.polygons)} tris, {len(o.data.materials)} roles")
print("[make_people] source heights / scale:", done)
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_people] exported", OUT)
