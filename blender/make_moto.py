"""
Courier scooter for the "Kurye" mode (Unity: VehicleSpec.Moto, Resources/Models/Moto.fbx): a 125 cc step-through
scooter (Honda Activa / Mondial / Kuba class: 1.30 m wheelbase, 12"/13" wheels, leg shield, flat floorboard, seat at
0.80 m), a rear rack with a courier top box (fictional "SARI PAKET" lettering) and the rider in a full-face helmet.

The scooter is built here from boxes, tubes and extruded side profiles (sdlib). The rider is CC0: Quaternius
"Universal Base Characters" male body posed with the middle frame of the "Universal Animation Library" Driving_Loop
clip (seated, arms forward), then IK-corrected in Blender so the wrists reach the grips and the feet stand on the
floorboard; the pose is baked into a static mesh (no skeleton in the FBX) and coloured as a courier (navy jacket,
dark trousers, gloves, shoes). Licences and files: docs/HAZIR_MODELLER.md.

Unity contract (BusModel / BusController with VehicleSpec.Moto):
  Body (everything sprung), Handlebar (origin on the steering axis, turns about VehicleSpec.Moto.SteerAxis),
  Wheel_F / Wheel_R (origin = hub), Rider (body + helmet, hidden in the rider's own camera), RiderArms (arms and
  gloves, stay visible there), Eye_Driver (helmet eye point). Materials: Paint (recoloured per instance), TailLight,
  HeadLight, Rim, Gauges, TopBox, ...

    blender -b --factory-startup --python-exit-code 1 --python blender/make_moto.py -- [--out <Moto.fbx>] [--blend <out.blend>]
Front faces Blender +Y, right side +X, z up; origin on the ground between the wheels (see sdlib.py).
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sdlib as sd  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
STAGE = os.path.join(REPO, "assets-staging")
UBC = sd.arg("--ubc", os.path.join(STAGE, "quaternius-universal-base-characters/extracted/Universal Base Characters[Standard]/Base Characters/Unity/Superhero_Male_FullBody.fbx"))
UAL = sd.arg("--ual", os.path.join(STAGE, "quaternius-universal-animation-library/extracted/Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx"))
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/Moto.fbx")))
BLEND = sd.arg("--blend")

# ---- key dimensions (metres, Blender space). VehicleSpec.Moto must follow these. ----
WR = 0.27                 # wheel radius (tyre)
FY, RY = 0.64, -0.66      # front / rear axle y (wheelbase 1.30)
SEAT_Z = 0.90             # seat top
FLOOR_Z = 0.385           # floorboard top
GRIP = Vector((0.31, 0.36, 1.05))     # right grip centre (left = mirrored x)
STEER_TOP = Vector((0, 0.43, 1.06))   # steering axis at the handlebar clamp
STEER_DIR = (Vector((0, FY, WR)) - STEER_TOP).normalized()   # down the fork to the front axle
PELVIS_Y = -.17           # rider's hip joint (the seat runs from y +0.03 back to -0.71)
LEAN = (("spine_01", 10), ("spine_02", 8), ("neck_01", -12))   # forward lean of the upper body (deg), head back up

sd.reset()
scene = bpy.context.scene

M = {
    "paint": sd.mat("Paint", 0xC62F2A, .35, .15),
    "black": sd.mat("BlackPlastic", 0x1B1C1F, .6),
    "grey": sd.mat("GreyPlastic", 0x3A3D42, .55),
    "chrome": sd.mat("Chrome", 0xD8DCE2, .15, 1.0),
    "engine": sd.mat("EngineMetal", 0x55585E, .45, .6),
    "seat": sd.mat("Seat", 0x18181A, .7),
    "tail": sd.mat("TailLight", 0x7A0A0A, .2, emit=0xFF2010, emit_strength=.3),
    "head": sd.mat("HeadLight", 0xFFFFFF, .05, .4, emit=0xFFF4DA, emit_strength=.5),
    "amber": sd.mat("Amber", 0xFF9A1A, .2, emit=0xFF8000, emit_strength=.2),
    "tyre": sd.mat("Tyre", 0x151515, .9),
    "rim": sd.mat("Rim", 0x2A2C30, .35, .7),
    "disc": sd.mat("BrakeDisc", 0xA8AEB5, .3, .9),
    "gauge": sd.mat("Gauges", 0x10181A, .2),
    "box": sd.mat("TopBox", 0xF5B400, .35, .05),
    "boxdark": sd.mat("TopBoxTrim", 0x1D1F24, .5),
    "print": sd.mat("TopBoxPrint", 0x1D1F24, .5),
    "red": sd.mat("TopBoxRed", 0xC8302A, .4),
    "plate": sd.mat("Plate", 0xF4F4F4, .5),
    "platetext": sd.mat("PlateText", 0x111111, .5),
    "mirror": sd.mat("MirrorChrome", 0xC9D2DC, .05, 1.0),
}


# ---------------------------------------------------------------- helpers
def profile(name, pts, width, material, x0=0.0, bevel=0.03, segs=3):
    """Side profile (y, z) extruded across `width` (centred on x0)."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    vs = [bm.verts.new((x0 - width / 2, y, z)) for y, z in pts]
    f = bm.faces.new(vs)
    ret = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=Vector((width, 0, 0)), verts=[e for e in ret["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = sd.link(name, me)
    o.data.materials.append(material)
    if bevel > 0:
        b = o.modifiers.new("Bevel", "BEVEL"); b.width = bevel; b.segments = segs; b.limit_method = "ANGLE"
    o.modifiers.new("Tri", "TRIANGULATE")   # concave n-gons: triangulate in Blender, not in Unity
    return o


def arc_strip(name, cy, cz, r, a0, a1, width, thick, material, n=14):
    """Curved strip (mudguard): arc around the axis x through (cy, cz), angles from +y towards +z (radians)."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    rows = []
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n
        d = Vector((0, math.cos(a), math.sin(a)))
        row = []
        for rr in (r, r + thick):
            for x in (-width / 2, width / 2):
                row.append(bm.verts.new((x, cy + d.y * rr, cz + d.z * rr)))
        rows.append(row)
    for i in range(n):
        a, b = rows[i], rows[i + 1]
        for (p, q) in ((0, 1), (3, 2), (2, 0), (1, 3)):   # inner, outer, left, right faces
            bm.faces.new((a[p], a[q], b[q], b[p]))
    bm.faces.new((rows[0][0], rows[0][2], rows[0][3], rows[0][1]))
    bm.faces.new((rows[-1][1], rows[-1][3], rows[-1][2], rows[-1][0]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = sd.link(name, me)
    o.data.materials.append(material)
    return o


def text(name, body, c, right, up, size, material):
    """Flat text mesh centred on c, reading along `right`, glyphs pointing `up`; front faces right x up."""
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body; cu.size = size; cu.align_x = "CENTER"; cu.align_y = "CENTER"; cu.resolution_u = 2
    tmp = bpy.data.objects.new(name + "_tmp", cu)
    scene.collection.objects.link(tmp)
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(tmp); bpy.data.curves.remove(cu)
    r = Vector(right).normalized(); u = Vector(up).normalized()
    n = r.cross(u).normalized(); u = n.cross(r).normalized()
    m = Matrix((r, u, n)).transposed().to_4x4(); m.translation = Vector(c)
    me.transform(m)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.normal_update()
    for f in bm.faces:
        if f.normal.dot(n) < 0:
            f.normal_flip()
    bm.to_mesh(me); bm.free()
    me.materials.clear(); me.materials.append(material)
    return sd.link(name, me)


def wheel(name, y, front):
    c = (0, y, WR)
    w = .11 if front else .125
    parts = [sd.tube(name + "T", (-w / 2, y, WR), (w / 2, y, WR), WR, WR, M["tyre"], segs=26),
             sd.tube(name + "Rim", (-w / 2 - .004, y, WR), (w / 2 + .004, y, WR), .165, .165, M["rim"], segs=20),
             sd.tube(name + "Hub", (-w / 2 - .02, y, WR), (w / 2 + .02, y, WR), .045, .045, M["chrome"], segs=10)]
    if front:
        parts.append(sd.tube(name + "Disc", (-w / 2 - .015, y, WR), (-w / 2 - .008, y, WR), .11, .11, M["disc"], segs=20))
    o = sd.join(name, parts)
    sd.set_origin(o, c)
    return o


# ---------------------------------------------------------------- scooter body (sprung)
body = []
# rear body: side panels / engine cover under the seat, up over the rear wheel to the tail
body.append(profile("RearBody", [(.08, .42), (-.14, .38), (-.34, .44), (-.42, .62), (-.86, .66), (-1.0, .70), (-1.0, .79),
                                 (-.86, .86), (-.10, .86), (.06, .80)], .36, M["paint"], bevel=.05))
# floor tunnel under the floorboard and the floorboard (rubber mat)
body.append(sd.box("Tunnel", (.30, .58, .16), (0, .10, .27), M["grey"], bevel=.03))
body.append(sd.box("Floor", (.38, .52, .05), (0, .12, FLOOR_Z - .025), M["black"], bevel=.015))
for k in range(5):
    body.append(sd.box("FloorRib", (.30, .012, .006), (0, -.06 + k * .09, FLOOR_Z + .002), M["grey"]))
# leg shield (front apron): paint outside, black plastic inside
body.append(profile("Apron", [(.36, .32), (.47, .32), (.55, .60), (.57, .93), (.52, 1.0), (.45, .99), (.43, .62)], .46, M["paint"], bevel=.05))
body.append(sd.box("ApronInner", (.42, .02, .55), (0, .425, .68), M["black"], bevel=.01, rot=(math.radians(-8), 0, 0)))
# glovebox hook / centre spine between the apron and the seat
body.append(sd.box("Spine", (.16, .30, .10), (0, .30, .45), M["paint"], bevel=.03))
# front indicators on the apron (Unity lights its own lamps over these: VehicleSpec.Moto IndFront)
for s in (-1, 1):
    body.append(sd.box("IndF", (.07, .03, .04), (s * .19, .555, .86), M["amber"], bevel=.008))
    body.append(sd.box("IndR", (.06, .03, .04), (s * .13, -1.005, .73), M["amber"], bevel=.008))
# seat
body.append(sd.box("Seat", (.32, .74, .09), (0, -.34, SEAT_Z - .045), M["seat"], bevel=.04))
body.append(sd.box("SeatBase", (.30, .70, .03), (0, -.34, SEAT_Z - .10), M["black"]))
# tail light, plate
body.append(sd.box("Tail", (.18, .04, .07), (0, -.995, .76), M["tail"], bevel=.015))
body.append(sd.box("PlateHolder", (.04, .10, .14), (0, -1.0, .63), M["black"]))
body.append(sd.box("Plate", (.20, .01, .11), (0, -1.055, .56), M["plate"]))
body.append(text("PlateTxt", "01 KRY 07", (0, -1.062, .56), (-1, 0, 0), (0, 0, 1), .05, M["platetext"]))
# rear fender / hugger over the rear wheel
body.append(arc_strip("RearHugger", RY, WR, .30, math.radians(70), math.radians(160), .14, .012, M["black"]))
# engine unit (unit swing) on the left of the rear wheel, air box, exhaust on the right
body.append(sd.box("Engine", (.11, .46, .17), (-.13, -.50, .30), M["engine"], bevel=.03))
body.append(sd.box("AirBox", (.09, .26, .14), (-.15, -.52, .47), M["grey"], bevel=.03))
body.append(sd.tube("Exhaust", (.12, -.30, .24), (.17, -.86, .36), .045, .05, M["engine"], segs=12))
body.append(sd.tube("ExhaustTip", (.17, -.86, .36), (.175, -.93, .38), .035, .035, M["chrome"], segs=10))
body.append(sd.box("HeatShield", (.02, .34, .07), (.205, -.62, .33), M["black"], bevel=.01, rot=(math.radians(12), 0, 0)))
body.append(sd.tube("Shock", (.10, -.72, .34), (.10, -.55, .70), .025, .025, M["chrome"], segs=8))
# grab rail + rack + courier top box
body.append(sd.tube("GrabL", (-.17, -.55, .86), (-.17, -.95, .88), .015, .015, M["black"], segs=8))
body.append(sd.tube("GrabR", (.17, -.55, .86), (.17, -.95, .88), .015, .015, M["black"], segs=8))
body.append(sd.box("Rack", (.36, .40, .025), (0, -.84, .895), M["black"]))
BOX = (.44, .42, .40); BOXC = Vector((0, -.86, .91 + BOX[2] / 2))
body.append(sd.box("TopBox", BOX, BOXC, M["box"], bevel=.03))
body.append(sd.box("TopBoxSeam", (BOX[0] + .006, BOX[1] + .006, .02), BOXC + Vector((0, 0, .09)), M["boxdark"]))
body.append(sd.box("TopBoxBase", (BOX[0] + .01, BOX[1] + .01, .03), BOXC - Vector((0, 0, BOX[2] / 2 - .015)), M["boxdark"]))
body.append(sd.box("TopBoxLock", (.06, .012, .04), BOXC + Vector((0, -BOX[1] / 2 - .004, .06)), M["chrome"]))
# fictional brand: a red parcel mark and "SARI PAKET" on both sides and the back
for s in (-1, 1):
    x = s * (BOX[0] / 2 + .002)
    body.append(sd.box("Stripe", (.004, BOX[1] - .04, .035), (x, BOXC.y, BOXC.z - .12), M["red"]))
    body.append(text("BoxTxt", "SARI PAKET", (x + s * .001, BOXC.y, BOXC.z - .03), (0, s, 0), (0, 0, 1), .062, M["print"]))
    body.append(sd.box("Mark", (.004, .07, .07), (x, BOXC.y, BOXC.z + .045), M["red"]))
yb = BOXC.y - BOX[1] / 2 - .002
body.append(text("BoxTxtBack", "SARI PAKET", (0, yb - .001, BOXC.z - .03), (-1, 0, 0), (0, 0, 1), .064, M["print"]))
body.append(sd.box("MarkBack", (.07, .004, .07), (0, yb, BOXC.z + .05), M["red"]))
body.append(sd.box("StripeBack", (BOX[0] - .04, .004, .035), (0, yb, BOXC.z - .12), M["red"]))
body_o = sd.join("Body", body)

# ---------------------------------------------------------------- steering (handlebar, cowl, fork, front fender)
steer = []
# fork legs along the steering axis, down to the front axle
for s in (-1, 1):
    a = Vector((s * .075, FY, WR)); b = Vector((s * .075, 0, 0)) + STEER_TOP + STEER_DIR * .14
    steer.append(sd.tube("Fork", a, b, .022, .026, M["chrome"] if s > 0 else M["chrome"], segs=10))
steer.append(sd.tube("SteerStem", STEER_TOP + STEER_DIR * .30, STEER_TOP, .03, .03, M["black"], segs=10))
# front mudguard on the fork
steer.append(arc_strip("FrontFender", FY, WR, .305, math.radians(10), math.radians(150), .13, .012, M["paint"]))
# handlebar cowl with the headlight in front and the speedometer behind
steer.append(sd.box("Cowl", (.46, .22, .14), STEER_TOP + Vector((0, .02, .0)), M["paint"], bevel=.05))
steer.append(sd.box("CowlTop", (.30, .16, .04), STEER_TOP + Vector((0, -.02, .075)), M["black"], bevel=.015))
steer.append(sd.box("Headlight", (.22, .04, .10), STEER_TOP + Vector((0, .13, -.005)), M["head"], bevel=.025))
steer.append(sd.box("Speedo", (.15, .02, .08), STEER_TOP + Vector((0, -.09, .07)), M["gauge"], bevel=.01, rot=(math.radians(-35), 0, 0)))
steer.append(sd.box("SpeedoRim", (.17, .015, .10), STEER_TOP + Vector((0, -.083, .07)), M["black"], bevel=.01, rot=(math.radians(-35), 0, 0)))
# bars, grips, levers, mirrors
steer.append(sd.tube("Bar", (-GRIP.x - .06, GRIP.y, GRIP.z), (GRIP.x + .06, GRIP.y, GRIP.z), .012, .012, M["black"], segs=8))
for s in (-1, 1):
    g = Vector((s * GRIP.x, GRIP.y, GRIP.z))
    steer.append(sd.tube("Grip", g - Vector((s * .055, 0, 0)), g + Vector((s * .065, 0, 0)), .02, .02, M["grey"], segs=10))
    steer.append(sd.tube("Lever", g + Vector((-s * .04, .045, .012)), g + Vector((s * .07, .06, .0)), .007, .006, M["chrome"], segs=6))
    steer.append(sd.box("Switch", (.05, .05, .04), g - Vector((s * .085, 0, 0)), M["black"], bevel=.01))
    stalk_a = Vector((s * .20, GRIP.y + .02, GRIP.z + .03)); stalk_b = Vector((s * .27, GRIP.y + .03, GRIP.z + .26))
    steer.append(sd.tube("MirrorStalk", stalk_a, stalk_b, .008, .008, M["black"], segs=6))
    steer.append(sd.box("MirrorHead", (.12, .035, .075), stalk_b + Vector((s * .03, .0, .03)), M["black"], bevel=.012))
    steer.append(sd.box("MirrorFace", (.10, .004, .058), stalk_b + Vector((s * .03, -.019, .03)), M["mirror"]))
handlebar = sd.join("Handlebar", steer)
sd.set_origin(handlebar, STEER_TOP)

wheels = [wheel("Wheel_F", FY, True), wheel("Wheel_R", RY, False)]


# ---------------------------------------------------------------- rider (CC0 Quaternius body, posed)
def rider():
    # the driving pose (action only)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=UAL)
    drive = [a for a in bpy.data.actions if "Driving_Loop" in a.name][0]
    drive.use_fake_user = True
    for o in [o for o in bpy.data.objects if o not in before]:
        bpy.data.objects.remove(o, do_unlink=True)
    keep = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=UBC)
    new = [o for o in bpy.data.objects if o not in keep]
    arm = [o for o in new if o.type == "ARMATURE"][0]
    for o in new:
        if o.type == "MESH" and (o.name.startswith("Eye")):
            bpy.data.objects.remove(o, do_unlink=True)
    bodym = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm][0]
    arm.animation_data_create()
    arm.animation_data.action = drive
    try:
        arm.animation_data.action_slot = drive.slots[0]
    except Exception:
        pass
    f0, f1 = drive.frame_range
    scene.frame_set(int((f0 + f1) / 2))
    bpy.context.view_layer.update()

    # sit him on the seat: pelvis about 0.11 m above the seat top, a little behind the floorboard
    pel = arm.matrix_world @ arm.pose.bones["pelvis"].head
    arm.location += Vector((0, PELVIS_Y, SEAT_Z + .11)) - pel
    bpy.context.view_layer.update()

    # the car-seat pose sits upright; on a scooter the rider leans a little towards the bars (arms are ~0.5 m)
    def lean(bone, deg):
        pb = arm.pose.bones[bone]
        mw = arm.matrix_world @ pb.matrix
        h = mw.translation.copy()
        r = Matrix.Translation(h) @ Matrix.Rotation(math.radians(-deg), 4, "X") @ Matrix.Translation(-h)
        pb.matrix = arm.matrix_world.inverted() @ (r @ mw)
        bpy.context.view_layer.update()
    for bone, deg in LEAN:
        lean(bone, deg)

    # IK: wrists to the grips, ankles onto the floorboard (poles: elbows out and down, knees forward and out)
    def empty(name, p):
        e = bpy.data.objects.new(name, None); scene.collection.objects.link(e); e.location = p
        return e
    targets = []
    for s, side in ((-1, "l"), (1, "r")):
        wrist = empty("IKhand_" + side, Vector((s * (GRIP.x - .015), GRIP.y - .075, GRIP.z + .015)))
        epole = empty("IKelbow_" + side, Vector((s * .75, -.25, .80)))
        ankle = empty("IKfoot_" + side, Vector((s * .135, .16, FLOOR_Z + .085)))
        kpole = empty("IKknee_" + side, Vector((s * .45, 1.2, 1.1)))
        targets += [wrist, epole, ankle, kpole]
        for bone, tgt, pole in (("lowerarm_" + side, wrist, epole), ("calf_" + side, ankle, kpole)):
            c = arm.pose.bones[bone].constraints.new("IK")
            c.target = tgt; c.pole_target = pole; c.chain_count = 3 if bone.startswith("lower") else 2
            c.pole_angle = math.radians(-90)
    bpy.context.view_layer.update()

    head_bone = arm.pose.bones["Head"]
    head_w = arm.matrix_world @ head_bone.head
    head_t = arm.matrix_world @ head_bone.tail
    hands = {s: arm.matrix_world @ arm.pose.bones["hand_" + s].head for s in "lr"}
    feet = {s: arm.matrix_world @ arm.pose.bones["foot_" + s].head for s in "lr"}

    # bake the pose (with the IK) into the mesh
    vl = bpy.context.view_layer
    for o in scene.objects:
        o.select_set(False)
    vl.objects.active = bodym; bodym.select_set(True)
    mod = [m for m in bodym.modifiers if m.type == "ARMATURE"][0]
    bpy.ops.object.modifier_apply(modifier=mod.name)
    mw = bodym.matrix_world.copy()
    bodym.parent = None; bodym.matrix_world = mw
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # lighter: ~half the triangles (seen at a few metres, or as arms from the helmet)
    dec = bodym.modifiers.new("Decimate", "DECIMATE"); dec.ratio = .5
    bpy.ops.object.modifier_apply(modifier=dec.name)
    for o in [arm] + targets:
        bpy.data.objects.remove(o, do_unlink=True)

    # materials by the dominant bone of each face
    names = {g.index: g.name.lower() for g in bodym.vertex_groups}
    bodym.data.materials.clear()
    mats = [sd.mat("Jacket", 0x2C3E66, .8), sd.mat("Pants", 0x353A44, .85), sd.mat("Glove", 0x26272A, .7),
            sd.mat("Shoes", 0x1A1A1C, .6), sd.mat("Skin", 0xC8946E, .6)]
    for m in mats:
        bodym.data.materials.append(m)
    bm = bmesh.new(); bm.from_mesh(bodym.data)
    dl = bm.verts.layers.deform.active

    def dom(v):
        d = v[dl]
        if not d:
            return ""
        return names.get(max(d.keys(), key=lambda k: d[k]), "")

    def kind(n):
        if any(n.startswith(k) for k in ("hand", "index", "middle", "ring", "pinky", "thumb")):
            return 2
        if n.startswith(("foot", "ball")):
            return 3
        if n.startswith(("thigh", "calf", "pelvis")):
            return 1
        if n.startswith(("head", "neck")):
            return 4
        return 0

    arm_face = {}
    for f in bm.faces:
        ks = [kind(dom(v)) for v in f.verts]
        f.material_index = max(set(ks), key=ks.count)
        arm_face[f.index] = all(any(dom(v).startswith(k) for k in ("upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb")) for v in f.verts)
    bm.to_mesh(bodym.data); bm.free()

    # split: arms + gloves (visible from the helmet camera) and the rest
    arms_o = bodym.copy(); arms_o.data = bodym.data.copy(); scene.collection.objects.link(arms_o)
    for o, keep_arms in ((bodym, False), (arms_o, True)):
        bm = bmesh.new(); bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        drop = [f for f in bm.faces if arm_face[f.index] != keep_arms]
        bmesh.ops.delete(bm, geom=drop, context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bm.to_mesh(o.data); bm.free()
        o.vertex_groups.clear()
    bodym.name = bodym.data.name = "Rider"
    arms_o.name = arms_o.data.name = "RiderArms"

    # full-face helmet over the head: shell, chin bar, visor
    up = (head_t - head_w).normalized()
    centre = head_w + up * .075 + Vector((0, .025, 0))   # the skull's middle: the shell covers chin to crown
    shell = bpy.data.meshes.new("HelmetShell")
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=12, radius=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * .15, v.co.y * .17, v.co.z * .165))
    # cut the bottom flat (neck opening)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -.135], context="VERTS")
    bm.to_mesh(shell); bm.free()
    helmet = sd.link("Helmet", shell)
    helmet.location = centre
    helmet.data.materials.append(sd.mat("HelmetShell", 0x1D1F24, .15, .1))
    for p in helmet.data.polygons:
        p.use_smooth = True
    visor = bpy.data.meshes.new("Visor")
    bm = bmesh.new()
    rows = []
    for i in range(7):
        a = math.radians(-62 + i * 124 / 6)
        row = []
        for z in (-.02, .06):
            row.append(bm.verts.new((math.sin(a) * .153, math.cos(a) * .173, z)))
        rows.append(row)
    for i in range(6):
        bm.faces.new((rows[i][0], rows[i + 1][0], rows[i + 1][1], rows[i][1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:   # facing out (+y)
        if f.normal.y < 0:
            f.normal_flip()
    bm.to_mesh(visor); bm.free()
    vo = sd.link("Visor", visor)
    vo.location = centre + Vector((0, .002, .0))
    vo.data.materials.append(sd.mat("Visor", 0x0E1216, .05, .3))
    chin = sd.box("ChinBar", (.18, .07, .07), centre + Vector((0, .125, -.095)), helmet.data.materials[0], bevel=.03)
    rider_o = sd.join("Rider", [bodym, helmet, vo, chin])
    eye = centre + Vector((0, .08, .02))
    print("[make_moto] rider: head", tuple(round(x, 3) for x in head_w), "helmet", tuple(round(x, 3) for x in centre),
          "eye", tuple(round(x, 3) for x in eye))
    for s in "lr":
        print("[make_moto] rider", s, "wrist", tuple(round(x, 3) for x in hands[s]), "ankle", tuple(round(x, 3) for x in feet[s]))
    return rider_o, arms_o, eye


have_rider = os.path.exists(UBC) and os.path.exists(UAL)
parts = [body_o, handlebar] + wheels
eye = Vector((0, -.18, 1.62))
if have_rider:
    r, a, eye = rider()
    parts += [r, a]
else:
    print("[make_moto] WARNING: CC0 rider sources missing (assets-staging); exporting the scooter without a rider")

root = bpy.data.objects.new("Moto", None)
scene.collection.objects.link(root)
for o in parts:
    o.parent = root
e = bpy.data.objects.new("Eye_Driver", None)
scene.collection.objects.link(e)
e.location = eye; e.parent = root

for o in parts:
    print("[make_moto] part", o.name, "tris", sum(len(p.vertices) - 2 for p in o.data.polygons))
print("[make_moto] total tris", sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in parts))

if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_moto] exported", OUT)
