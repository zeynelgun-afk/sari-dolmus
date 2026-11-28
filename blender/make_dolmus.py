"""
Builds the yellow dolmus WITH a full interior and exports FBX for Unity. Body: the classic Turkish dolmus
(Karsan J9 Premier / J10 style, notes in docs/GERCEKCILIK_PLANI.md): a flat, almost vertical nose with a big,
slightly raked windscreen, front wheels right under the cab, high roof. No maker badges. Proportions are our
estimate from the J10 data (6.27 m long, 1.95 m wide, 2.47 m high); wheel positions kept from the earlier van.

Run headless (from the repo root):
    blender --background --factory-startup --python-exit-code 1 --python blender/make_dolmus.py -- --out unity/SariDolmus/Assets/Resources/Models/Dolmus.fbx
Add  --blend blender/out/Dolmus.blend  to also save an editable .blend file.

Coordinates: everything is authored in "JS space" (the bus-local frame of index.html: x = vehicle LEFT,
y = up, z = forward) and mapped with js() to Blender: front -> +Y, up -> +Z, vehicle right (curb, door) -> +X.
With the FBX settings below Unity sees +Z forward, +Y up, +X right, i.e. Unity x = -JS x
(checked empirically with the AutoShot test, not derived from axis theory).

Unity contract (BusModel.cs): objects Body, Door, SteeringWheel, Wheel_FL/FR/RL/RR, Needle_Speed, Needle_Rpm,
DashFan (origins at their pivots), empties Seat_00..Seat_13,
Seat_Driver, Eye_Driver, Eye_Passenger. Materials: names containing "Tail" act as brake lights,
"Glass" becomes transparent, "InteriorLight" is emissive.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

# ---------------------------------------------------------------- args
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def arg(name, default=None):
    return argv[argv.index(name) + 1] if name in argv else default

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.abspath(arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/Dolmus.fbx")))
BLEND = arg("--blend")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# ---------------------------------------------------------------- materials
def srgb(h):
    """hex sRGB -> linear rgb tuple"""
    c = [((h >> s) & 255) / 255.0 for s in (16, 8, 0)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)

def mat(name, hexcol, rough=0.5, metal=0.0, emit=None, emit_strength=0.0, coat=0.0, alpha=1.0):
    m = bpy.data.materials.new(name)
    rgb = srgb(hexcol)
    m.diffuse_color = (*rgb, alpha)            # viewport / workbench colour
    m.roughness = rough
    m.metallic = metal
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if "Coat Weight" in b.inputs:
        b.inputs["Coat Weight"].default_value = coat
    elif "Clearcoat" in b.inputs:
        b.inputs["Clearcoat"].default_value = coat
    if emit is not None:
        key = "Emission Color" if "Emission Color" in b.inputs else "Emission"
        b.inputs[key].default_value = (*srgb(emit), 1.0)
        b.inputs["Emission Strength"].default_value = emit_strength
    if alpha < 1.0:
        b.inputs["Alpha"].default_value = alpha
        if hasattr(m, "surface_render_method"):
            m.surface_render_method = "BLENDED"
    return m

M = {
    "paint": mat("Paint", 0xF2AB00, 0.25, 0.05, coat=1.0),
    "inner": mat("InteriorPanel", 0xC9CBC6, 0.7),
    "ceiling": mat("Headliner", 0xDCDAD2, 0.9),
    "floor": mat("FloorRubber", 0x2E3033, 0.95),
    "black": mat("BlackPlastic", 0x1B1C1F, 0.55),
    "dash": mat("DashPlastic", 0x2A2C30, 0.6),
    "glass": mat("Glass", 0x1A2228, 0.04, 0.2, alpha=0.32),
    "chrome": mat("Chrome", 0xE4E8EE, 0.12, 1.0),
    "tail": mat("TailLight", 0x8A0B08, 0.12, emit=0xFF1A10, emit_strength=0.3),
    "amber": mat("Amber", 0xFF9A1A, 0.15, emit=0xFF8000, emit_strength=0.3),
    "head": mat("HeadLight", 0xFFFFFF, 0.05, 0.4, emit=0xFFF3D6, emit_strength=0.7),
    "white": mat("WhiteLight", 0xF2F2F2, 0.1, emit=0xFFFFFF, emit_strength=0.15),
    "ilight": mat("InteriorLight", 0xFFFFFF, 0.3, emit=0xFFF6E0, emit_strength=1.5),
    "tyre": mat("Tyre", 0x161617, 0.92),
    "rim": mat("Rim", 0x9AA0A8, 0.3, 0.85),
    "plate": mat("Plate", 0xF4F4F4, 0.5),
    "seat": mat("SeatFabric", 0x27354A, 0.95),
    "seat2": mat("SeatTrim", 0x1C1E22, 0.8),
    "steel": mat("SeatFrame", 0x8A9098, 0.35, 0.8),
    "gauge": mat("Gauges", 0x0E0F11, 0.2, emit=0xF2E7C9, emit_strength=0.25),
    "wood": mat("CashTray", 0x6B4A2F, 0.6),
    # instrument cluster (Unity: "DialMarks" and "Needle" get backlight emission in BusModel)
    "dialface": mat("DialFace", 0x101215, 0.35),
    "dialmark": mat("DialMarks", 0xF2E7C9, 0.4, emit=0xF2E7C9, emit_strength=0.6),
    "redmark": mat("DialRedZone", 0xD8261C, 0.4),
    "needle": mat("Needle", 0xFF5A1A, 0.3, emit=0xFF5A1A, emit_strength=1.0),
    "lampg": mat("LampGreen", 0x1E8A3C, 0.3),
    "lampr": mat("LampRed", 0xB3201A, 0.3),
    "lampb": mat("LampBlue", 0x1F4FB8, 0.3),
    "nazar": mat("NazarBlue", 0x1446A8, 0.08, coat=1.0),
    "nazar2": mat("NazarLight", 0x7EC8F0, 0.08, coat=1.0),
    # centre stack / radio (Unity: "DisplayText" and "LedGreen" get emission in BusModel)
    "piano": mat("PianoBlack", 0x0B0C0E, 0.12, coat=1.0),
    "trim": mat("TrimSilver", 0x9AA0A6, 0.3, 0.7),
    "radio": mat("RadioFace", 0x222428, 0.45),
    "lcd": mat("RadioLCD", 0x08151A, 0.08),
    "dtext": mat("DisplayText", 0x8FEAFF, 0.3, emit=0x8FEAFF, emit_strength=1.2),
    "led": mat("LedGreen", 0x3CFF6A, 0.3, emit=0x3CFF6A, emit_strength=1.0),
    "label": mat("LabelWhite", 0xD8D8D8, 0.5),
    "emboss": mat("DashEmboss", 0x44474D, 0.6),
    "rubber": mat("KnobRubber", 0x151619, 0.8),
    "paper": mat("Paper", 0xE8E2D0, 0.9),
    "tissue": mat("TissueBox", 0x3D7BC4, 0.6),
    "amberbead": mat("Kehribar", 0xC07A1E, 0.2, coat=1.0),
    "velvet": mat("DashVelvet", 0x5E1220, 0.95),
    "gold": mat("GoldTrim", 0xD4A42A, 0.35, 0.6),
}

# ---------------------------------------------------------------- helpers
def js(x, y, z):
    """JS bus-local (x left, y up, z forward) -> Blender (front +Y, up +Z, vehicle right +X).
    Verified in Unity with AutoShot: with the FBX settings below, Unity X = Blender X and Unity Z = Blender Y."""
    return Vector((-x, z, y))

def link(name, me):
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    return o

def obox(name, c, size, material, ax=(1, 0, 0), ay=(0, 1, 0), bevel=0.0):
    """Oriented box in JS space: centre c, full size (sx, sy, sz) along axes ax, ay and az = ax x ay."""
    ax = Vector(ax).normalized(); ay = Vector(ay).normalized(); az = ax.cross(ay).normalized()
    ay = az.cross(ax).normalized()
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    vs = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                p = Vector(c) + ax * sx * hx + ay * sy * hy + az * sz * hz
                vs.append(bm.verts.new(js(*p)))
    idx = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    for f in idx:
        bm.faces.new([vs[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = link(name, me)
    o.data.materials.append(material)
    if bevel > 0:
        md = o.modifiers.new("Bevel", "BEVEL"); md.width = bevel; md.segments = 3; md.limit_method = "ANGLE"
    return o

def box(name, size, c, material, bevel=0.0):
    return obox(name, c, size, material, bevel=bevel)

def prism(name, x, thick, zy, material):
    """Convex (z, y) polygon in JS space extruded `thick` along x, centred on x."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    a = [bm.verts.new(js(x - thick / 2, y, z)) for z, y in zy]
    b = [bm.verts.new(js(x + thick / 2, y, z)) for z, y in zy]
    bm.faces.new(a); bm.faces.new(list(reversed(b)))
    n = len(zy)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((a[i], a[j], b[j], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = link(name, me)
    o.data.materials.append(material)
    return o

def tube(name, c, axis, r, length, material, segs=16, cap=True):
    """Cylinder in JS space along `axis`."""
    a = Vector(axis).normalized()
    u = a.orthogonal().normalized(); v = a.cross(u).normalized()
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    ring0, ring1 = [], []
    for i in range(segs):
        t = 2 * math.pi * i / segs
        d = u * math.cos(t) * r + v * math.sin(t) * r
        ring0.append(bm.verts.new(js(*(Vector(c) - a * length / 2 + d))))
        ring1.append(bm.verts.new(js(*(Vector(c) + a * length / 2 + d))))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
    if cap:
        bm.faces.new(list(reversed(ring0))); bm.faces.new(ring1)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    for p in me.polygons:
        p.use_smooth = True
    o = link(name, me)
    o.data.materials.append(material)
    return o

def torus(name, c, axis, R, r, material, seg=36, ring=12, squash=1.0):
    a = Vector(axis).normalized()
    u = a.orthogonal().normalized(); v = a.cross(u).normalized()
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    grid = []
    for i in range(seg):
        t = 2 * math.pi * i / seg
        radial = u * math.cos(t) + v * math.sin(t)
        row = []
        for j in range(ring):
            s = 2 * math.pi * j / ring
            p = Vector(c) + radial * (R + r * math.cos(s)) + a * (r * math.sin(s) * squash)
            row.append(bm.verts.new(js(*p)))
        grid.append(row)
    for i in range(seg):
        for j in range(ring):
            bm.faces.new((grid[i][j], grid[(i + 1) % seg][j], grid[(i + 1) % seg][(j + 1) % ring], grid[i][(j + 1) % ring]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    for p in me.polygons:
        p.use_smooth = True
    o = link(name, me)
    o.data.materials.append(material)
    return o

def apply_mods(o):
    with bpy.context.temp_override(active_object=o, object=o, selected_objects=[o], selected_editable_objects=[o]):
        for md in list(o.modifiers):
            bpy.ops.object.modifier_apply(modifier=md.name)

def join(name, objs):
    """Join into one object (modifiers applied first; join would silently drop them)."""
    objs = [o for o in objs if o is not None]
    for o in objs:
        if o.modifiers:
            apply_mods(o)
    with bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs, selected_objects=objs):
        bpy.ops.object.join()
    o = objs[0]
    o.name = name; o.data.name = name
    return o

def set_origin(o, js_point):
    """Move the object origin to js_point without moving the geometry."""
    p = js(*js_point)
    o.data.transform(__import__("mathutils").Matrix.Translation(-p))
    o.location = p

def text(name, body, c, right, up, size, material, align="CENTER"):
    """Flat text mesh in JS space, centred on c, reading along `right` with glyphs pointing `up`.
    Faces the viewer on the right x up side (computed in Blender space, js() is a reflection).
    Triangulated, single-sided, faces flipped to the front."""
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body
    cu.size = size
    cu.align_x = align
    cu.align_y = "CENTER"
    cu.resolution_u = 3
    tmp = bpy.data.objects.new(name + "_tmp", cu)
    scene.collection.objects.link(tmp)
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(tmp)
    bpy.data.curves.remove(cu)
    r = js(*right).normalized(); u = js(*up).normalized()
    n = r.cross(u).normalized(); u = n.cross(r).normalized()
    m = Matrix((r, u, n)).transposed().to_4x4()
    m.translation = js(*c)
    me.transform(m)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.normal_update()
    for f in bm.faces:
        if f.normal.dot(n) < 0:
            f.normal_flip()
    bm.to_mesh(me); bm.free()
    me.materials.clear(); me.materials.append(material)
    return link(name, me)

DASH_R, DASH_U = (-1, 0, 0), (0, 1, 0)      # reading directions on the dash face (driver looks along +z)

def dash_text(name, body, x, y, z, size, material, align="CENTER"):
    return text(name, body, (x, y, z), DASH_R, DASH_U, size, material, align)

def empty(name, js_point, parent):
    e = bpy.data.objects.new(name, None)
    scene.collection.objects.link(e)
    e.empty_display_size = 0.15
    e.location = js(*js_point)
    e.parent = parent
    return e

# ---------------------------------------------------------------- shell
def profile_points():
    """Same path as the ExtrudeGeometry shape in index.html, (z forward, y up)."""
    pts = []
    def arc(cz, cy, r, a0, a1, n=20):
        for i in range(n + 1):
            a = a0 + (a1 - a0) * i / n
            pts.append((cz + r * math.cos(a), cy + r * math.sin(a)))
    def quad(p0, c, p1, n=10):
        for i in range(1, n + 1):
            t = i / n
            pts.append(((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * c[0] + t * t * p1[0],
                        (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * c[1] + t * t * p1[1]))
    A, ar, cy = 0.143, 0.56, 0.42
    pts.append((-3.45, 0.5))
    pts.append((-2.05 - ar * math.cos(A), 0.5)); arc(-2.05, cy, ar, math.pi - A, A)
    pts.append((2.35 - ar * math.cos(A), 0.5)); arc(2.35, cy, ar, math.pi - A, A)
    # flat J9/J10 nose: short overhang, vertical front panel, then the windscreen line (WS_* below) to the roof
    pts.append((2.95, 0.5)); quad((2.95, 0.5), (3.0, 0.5), (3.0, 0.6))
    pts.append((3.0, 1.45)); quad((3.0, 1.45), (3.0, 1.55), (2.97, 1.6))
    pts.append((2.72, 2.55)); quad((2.72, 2.55), (2.67, 2.75), (2.45, 2.75))
    pts.append((-3.18, 2.75)); quad((-3.18, 2.75), (-3.45, 2.75), (-3.45, 2.5))
    out = []
    for p in pts:
        if not out or (abs(out[-1][0] - p[0]) > 1e-5 or abs(out[-1][1] - p[1]) > 1e-5):
            out.append(p)
    if abs(out[0][0] - out[-1][0]) < 1e-5 and abs(out[0][1] - out[-1][1]) < 1e-5:
        out.pop()
    return out

def offset_polygon(pts, d):
    """Grow a closed 2D polygon outward by d (three.js bevelSize does the same), mitred corners."""
    area = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    sgn = 1 if area > 0 else -1
    out = []
    n = len(pts)
    for i in range(n):
        p0, p1, p2 = Vector(pts[i - 1]), Vector(pts[i]), Vector(pts[(i + 1) % n])
        e1 = (p1 - p0).normalized(); e2 = (p2 - p1).normalized()
        n1 = Vector((e1.y, -e1.x)) * sgn; n2 = Vector((e2.y, -e2.x)) * sgn
        m = (n1 + n2)
        m = m.normalized() if m.length > 1e-6 else n1
        k = max(m.dot(n1), 0.35)
        q = p1 + m * (d / k)
        out.append((q.x, q.y))
    return out

WALL = 0.05          # shell thickness
HALF_W = 1.0         # outer half width (1.8 extrude + 0.1 bevel each side, like the JS van)

def shell():
    prof = offset_polygon(profile_points(), 0.1)
    me = bpy.data.meshes.new("Shell")
    bm = bmesh.new()
    vs = [bm.verts.new(js(-HALF_W, y, z)) for z, y in prof]
    face = bm.faces.new(vs)
    ret = bmesh.ops.extrude_face_region(bm, geom=[face])
    moved = [e for e in ret["geom"] if isinstance(e, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=js(2 * HALF_W, 0, 0), verts=moved)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = link("Shell", me)
    o.data.materials.append(M["paint"])
    o.data.materials.append(M["inner"])       # slot 1: inside faces + cut edges
    bev = o.modifiers.new("Bevel", "BEVEL"); bev.width = 0.1; bev.segments = 6; bev.limit_method = "ANGLE"; bev.angle_limit = math.radians(40)
    so = o.modifiers.new("Solidify", "SOLIDIFY"); so.thickness = WALL; so.offset = -1.0
    so.material_offset = 1; so.material_offset_rim = 1; so.use_rim = True
    apply_mods(o)
    return o

def cut(target, cutters):
    for c in cutters:
        md = target.modifiers.new("Cut", "BOOLEAN"); md.operation = "DIFFERENCE"; md.object = c
        md.solver = "EXACT"
        apply_mods(target)
        bpy.data.objects.remove(c, do_unlink=True)

# window openings (JS space). Windshield leans back by n_ws from vertical (profile line (2.97,1.6)->(2.72,2.55),
# ~15 deg, the near-upright J9 screen). WS_C sits mid-wall: outer line midpoint minus half the wall along the normal.
n_ws = math.atan2(0.25, 0.95)
WS_UP = (0, math.cos(n_ws), -math.sin(n_ws))     # along the glass, upward
WS_N = (0, math.sin(n_ws), math.cos(n_ws))       # outward normal
WS_C = (0, 2.10 - 0.025 * WS_N[1], 2.942 - 0.025 * WS_N[2])
WS_LEN = 0.88                                    # glass height along the slope (base y ~1.67, top ~2.52)
CAB_DZ = 0.45   # the whole cockpit (dash, wheel, pedals, front seats, eye) sits this much further forward than in the
                # old long-bonnet van: the J9 driver sits just behind the front axle, close to the screen
SIDE_WINS = {  # side -> list of (z centre, length, y centre, height)
    -1: [(-2.5, 1.06, 2.12, 0.78), (-1.3, 1.06, 2.12, 0.78), (0.86, 0.66, 2.12, 0.78)],
    1: [(-2.5, 1.06, 2.12, 0.78), (-1.3, 1.06, 2.12, 0.78), (-0.1, 1.06, 2.12, 0.78), (0.86, 0.66, 2.12, 0.78)],
}
# Cab door windows: front edge runs parallel to the windshield slope, 0.15 m behind its outer line (slim A-pillar);
# the J9 cab doors have big windows reaching back to the B-pillar.
def _ws_outer_z(y):
    return 3.067 - (y - 1.625) * (0.25 / 0.95)
CAB_WIN = [(1.45, 1.72), (_ws_outer_z(1.72) - 0.15, 1.72), (_ws_outer_z(2.28) - 0.15, 2.28), (1.45, 2.28)]
def _grow(zy, d):
    cz = sum(p[0] for p in zy) / len(zy); cy = sum(p[1] for p in zy) / len(zy)
    return [(z + math.copysign(d, z - cz), y + math.copysign(d, y - cy)) for z, y in zy]
DOOR = (-0.15, 1.12, 1.53, 1.9)  # z centre, length, y centre, height (curb side, JS -x)

body = shell()
cutters = [obox("CutWS", WS_C, (1.72, WS_LEN, 0.5), M["black"], ay=WS_UP),
           box("CutRear", (1.62, 0.92, 0.5), (0, 2.03, -3.55), M["black"])]
for s, wins in SIDE_WINS.items():
    for z, L, y, h in wins:
        cutters.append(box("CutSide", (0.4, h, L), (s * HALF_W, y, z), M["black"]))
    # narrow in x so it cannot bite into the windshield frame just inside the side wall
    cutters.append(prism("CutCab", s * HALF_W, 0.24, CAB_WIN, M["black"]))
cutters.append(box("CutDoor", (0.4, DOOR[3], DOOR[1]), (-HALF_W, DOOR[2], DOOR[0]), M["black"]))
cut(body, cutters)

parts = [body]
# glazing (transparent) + black rubber surrounds
parts.append(obox("WSGlass", WS_C, (1.74, WS_LEN + 0.02, 0.012), M["glass"], ay=WS_UP))
parts.append(box("RearGlass", (1.64, 0.94, 0.012), (0, 2.03, -3.55 + WALL / 2), M["glass"]))
for s, wins in SIDE_WINS.items():
    for z, L, y, h in wins:
        parts.append(box("SideGlass", (0.012, h + 0.02, L + 0.02), (s * (HALF_W - WALL / 2), y, z), M["glass"]))
        parts.append(box("Seal", (0.02, 0.03, L + 0.06), (s * (HALF_W + 0.005), y - h / 2 - 0.015, z), M["black"]))
    parts.append(prism("CabGlass", s * (HALF_W - WALL / 2), 0.012, _grow(CAB_WIN, 0.01), M["glass"]))
    parts.append(box("Seal", (0.02, 0.03, CAB_WIN[1][0] - CAB_WIN[0][0] + 0.06),
                     (s * (HALF_W + 0.005), CAB_WIN[0][1] - 0.015, (CAB_WIN[0][0] + CAB_WIN[1][0]) / 2), M["black"]))

# ---------------------------------------------------------------- exterior details
for s in (-1, 1):
    parts.append(box("Handle", (0.06, 0.05, 0.2), (s * 1.02, 1.62, 1.6), M["black"], bevel=0.01))       # cab doors
    parts.append(box("Marker", (0.05, 0.05, 0.12), (s * 1.0, 0.92, 2.88), M["amber"], bevel=0.01))
    # tall bus mirrors on arms off the A-pillar
    parts.append(box("MirrorArm", (0.24, 0.04, 0.05), (s * 1.12, 1.95, 2.72), M["black"]))
    parts.append(box("MirrorArm", (0.2, 0.04, 0.05), (s * 1.1, 1.45, 2.78), M["black"]))
    parts.append(box("Mirror", (0.08, 0.5, 0.22), (s * 1.24, 1.7, 2.72), M["black"], bevel=0.03))
    parts.append(box("MirrorGlass", (0.01, 0.44, 0.18), (s * 1.24, 1.7, 2.605), M["chrome"]))
parts.append(box("Rail", (0.01, 0.03, 2.8), (-1.005, 1.67, -1.75), M["black"]))   # sliding-door rail

# rear
for s in (-1, 1):
    parts.append(box("LampHousing", (0.17, 1.06, 0.07), (s * 0.87, 1.2, -3.55), M["black"], bevel=0.03))
    parts.append(box("TailLamp", (0.13, 0.5, 0.05), (s * 0.87, 1.38, -3.575), M["tail"], bevel=0.02))
    parts.append(box("Indicator", (0.13, 0.18, 0.05), (s * 0.87, 1.0, -3.575), M["amber"], bevel=0.02))
    parts.append(box("Reverse", (0.13, 0.16, 0.05), (s * 0.87, 0.8, -3.575), M["white"], bevel=0.02))
parts.append(box("ThirdBrake", (0.55, 0.06, 0.04), (0, 2.76, -3.56), M["tail"], bevel=0.015))
parts.append(tube("Emblem", (0, 1.4, -3.565), (0, 0, 1), 0.09, 0.03, M["chrome"], segs=24))
parts.append(box("RearBumper", (2.06, 0.3, 0.36), (0, 0.6, -3.55), M["black"], bevel=0.08))
parts.append(box("RearPlate", (0.56, 0.12, 0.01), (0, 0.94, -3.565), M["plate"]))

# front: flat face at z 3.1 (profile 3.0 + 0.1 offset). J9 layout: wide black grille band between rectangular
# headlamps, amber indicators under them, a deep black bumper with the plate, no badge.
FZ = 3.1
parts.append(box("Grille", (1.0, 0.26, 0.03), (0, 1.05, FZ + 0.012), M["black"], bevel=0.015))
for k in range(4):
    parts.append(box("GrilleBar", (0.94, 0.018, 0.016), (0, 0.96 + k * 0.06, FZ + 0.03), M["chrome"]))
parts.append(box("GrilleTrim", (1.86, 0.03, 0.02), (0, 1.2, FZ + 0.008), M["chrome"]))     # chrome strip across
for s in (-1, 1):
    parts.append(box("HeadHousing", (0.36, 0.24, 0.03), (s * 0.68, 1.05, FZ + 0.012), M["black"], bevel=0.015))
    parts.append(box("HeadLamp", (0.3, 0.18, 0.02), (s * 0.68, 1.05, FZ + 0.026), M["head"], bevel=0.012))
    parts.append(box("FrontIndicator", (0.3, 0.07, 0.02), (s * 0.68, 0.88, FZ + 0.018), M["amber"], bevel=0.01))
    parts.append(tube("Fog", (s * 0.7, 0.6, FZ + 0.2), (0, 0, 1), 0.05, 0.02, M["head"]))
parts.append(box("FrontBumper", (2.06, 0.34, 0.36), (0, 0.62, FZ + 0.01), M["black"], bevel=0.08))
parts.append(box("FrontPlate", (0.52, 0.11, 0.01), (0, 0.64, FZ + 0.195), M["plate"]))
parts.append(box("FrontStep", (0.5, 0.025, 0.08), (0, 1.32, FZ + 0.02), M["black"], bevel=0.008))   # windscreen-cleaning step
# wipers: built and animated in Unity (Windscreen.cs) so they can sweep the rain off; not part of the body mesh

# roof: A/C unit + marker lights (sit on the 2.85 roof line)
parts.append(box("AC", (1.26, 0.24, 1.46), (0, 2.97, -0.62), M["black"], bevel=0.08))
for fx in (-0.3, 0.3):
    parts.append(tube("Fan", (fx, 3.1, -0.62), (0, 1, 0), 0.25, 0.02, M["dash"], segs=28))
for x in (-0.3, 0, 0.3):
    parts.append(box("RoofMarker", (0.12, 0.04, 0.05), (x, 2.87, 2.3), M["amber"], bevel=0.015))

# ---------------------------------------------------------------- interior
FLOOR_Y = 0.62
parts.append(box("Floor", (1.9, 0.06, 5.3), (0, FLOOR_Y - 0.03, -0.75), M["floor"]))
parts.append(box("CabFloor", (1.9, 0.06, 1.15), (0, FLOOR_Y - 0.03, 2.47), M["floor"]))
for s in (-1, 1):   # front wheel arches come up into the cab under the front seats (forward-control layout)
    parts.append(box("FrontArchHump", (0.3, 0.4, 1.12), (s * 0.81, FLOOR_Y + 0.2, 2.35), M["inner"], bevel=0.05))
for k in range(26):                                   # floor ridges
    parts.append(box("Ridge", (1.86, 0.008, 0.02), (0, FLOOR_Y + 0.004, -3.3 + k * 0.2), M["black"]))
parts.append(box("DoorStep", (0.35, 0.18, 1.1), (-0.8, FLOOR_Y - 0.2, DOOR[0]), M["floor"]))
parts.append(box("StepEdge", (0.04, 0.02, 1.1), (-0.96, FLOOR_Y - 0.11, DOOR[0]), M["amber"]))
for z in (-2.05,):                                    # rear wheel-arch humps inside
    for s in (-1, 1):
        parts.append(box("ArchHump", (0.28, 0.32, 1.1), (s * 0.82, FLOOR_Y + 0.16, z), M["inner"], bevel=0.05))
parts.append(box("Headliner", (1.86, 0.02, 5.85), (0, 2.78, -0.575), M["ceiling"]))   # stops before the windshield
for s in (-1, 1):                                     # light strips + grab rails
    parts.append(box("LightStrip", (0.12, 0.02, 4.6), (s * 0.55, 2.765, -1.0), M["ilight"]))
    parts.append(tube("GrabRail", (s * 0.7, 2.55, -1.0), (0, 0, 1), 0.016, 4.4, M["chrome"]))
    for z in (-3.1, -1.0, 1.1):
        parts.append(tube("RailPost", (s * 0.7, 2.66, z), (0, 1, 0), 0.012, 0.22, M["chrome"]))
parts.append(tube("DoorPole", (-0.7, 1.7, 0.45), (0, 1, 0), 0.018, 2.1, M["chrome"]))
parts.append(box("RearWall", (1.9, 1.0, 0.02), (0, 1.1, -3.5), M["inner"]))

# dashboard + cab. Authored at the old van's positions and moved forward by CAB_DZ as one block below
# (everything from here to the steering column, plus the movers, the steering wheel, front seats and eye).
_cab_start = len(parts)
# dashboard fills the space from the driver up to the windshield base (top at y 1.56, rear face at z 1.75)
parts.append(box("Dash", (1.9, 0.56, 0.87), (0, 1.28, 2.185), M["dash"], bevel=0.04))
parts.append(box("DashPad", (1.9, 0.03, 0.8), (0, 1.575, 2.15), M["black"], bevel=0.01))
parts.append(box("Toeboard", (1.9, 0.4, 0.05), (0, 0.82, 2.5), M["floor"]))
movers = []      # separate objects Unity animates (needles, dash fan)

# --- instrument cluster: a panel perpendicular to the steering column, under a hood, seen through the wheel
CL_N = Vector((0, 0.423, -0.906)).normalized()      # faces the driver (same as the column axis)
CL_UP = Vector((0, 0.906, 0.423)).normalized()
CL_RIGHT = Vector((-1, 0, 0))                        # driver's screen-right = JS -x
# Sits fully in front of the dash face (z 1.75) and ~5 cm behind the wheel plane (parallel to it), so the
# dash top cannot hide the dials and the hood/cheeks stay clear of the wheel rim (radius 0.19).
CL_C = Vector((0.5, 1.45, 1.693))
parts.append(obox("ClusterPanel", tuple(CL_C), (0.5, 0.2, 0.02), M["black"], ay=tuple(CL_UP)))
parts.append(obox("ClusterHood", (0.5, 1.56, 1.74), (0.56, 0.025, 0.06), M["dash"], bevel=0.008))
for s in (-1, 1):
    parts.append(obox("ClusterCheek", (0.5 + s * 0.27, 1.48, 1.725), (0.02, 0.16, 0.06), M["dash"]))

def dial(name, dx, ticks, red_from=None, labels=(), unit="", lcd=""):
    """Round gauge: face, chrome bezel, backlit ticks (0 at lower-left, 270 deg clockwise), numerals on the
    major ticks, a unit label, an LCD and a separate needle."""
    c = CL_C + Vector((dx, 0, 0)) + CL_N * 0.011
    parts.append(tube(name + "Face", tuple(c), tuple(CL_N), 0.075, 0.004, M["dialface"], segs=36))
    parts.append(torus(name + "Bezel", tuple(c + CL_N * 0.003), tuple(CL_N), 0.078, 0.005, M["chrome"], seg=36, ring=8))
    def d(theta):
        t = math.radians(theta)
        return CL_UP * math.cos(t) + CL_RIGHT * math.sin(t)
    for k in range(ticks):
        th = -135 + 270 * k / (ticks - 1)
        major = k % 2 == 0
        L = 0.018 if major else 0.01
        dk = d(th)
        m = M["redmark"] if red_from is not None and k >= red_from else M["dialmark"]
        parts.append(obox(name + "Tick", tuple(c + CL_N * 0.003 + dk * (0.066 - L / 2)), (0.003 if major else 0.002, L, 0.002), m,
                          ax=tuple(CL_N.cross(dk)), ay=tuple(dk)))
    for i, lab in enumerate(labels):     # numerals on the major (even) ticks, inside the tick ring
        th = -135 + 270 * (2 * i) / (ticks - 1)
        m = M["redmark"] if red_from is not None and 2 * i >= red_from else M["dialmark"]
        parts.append(text(name + "Num", lab, tuple(c + CL_N * 0.0035 + d(th) * 0.037), tuple(CL_RIGHT), tuple(CL_UP), 0.012, m))
    if unit:
        parts.append(text(name + "Unit", unit, tuple(c + CL_N * 0.0035 + CL_UP * 0.016), tuple(CL_RIGHT), tuple(CL_UP), 0.0075, M["dialmark"]))
    # small LCD (odometer / gear) in the lower half
    lc = c + CL_N * 0.003 - CL_UP * 0.042
    parts.append(obox(name + "LCD", tuple(lc), (0.034, 0.014, 0.002), M["gauge"], ay=tuple(CL_UP)))
    if lcd:
        parts.append(text(name + "LCDText", lcd, tuple(lc + CL_N * 0.0015), tuple(CL_RIGHT), tuple(CL_UP), 0.009, M["dtext"]))
    d0 = d(-135)
    nd = join("Needle_" + name, [
        obox("NeedleBar", tuple(c + CL_N * 0.006 + d0 * 0.024), (0.004, 0.068, 0.002), M["needle"], ax=tuple(CL_N.cross(d0)), ay=tuple(d0)),
        tube("NeedleCap", tuple(c + CL_N * 0.008), tuple(CL_N), 0.01, 0.006, M["black"], segs=16)])
    set_origin(nd, tuple(c))
    movers.append(nd)

dial("Speed", -0.11, 11, labels=("0", "40", "80", "120", "160", "200"), unit="km/h", lcd="128450")  # driver's right
dial("Rpm", 0.11, 11, red_from=9, labels=("0", "1", "2", "3", "4", "5"), unit="x1000", lcd="D")       # red from 4500
lamp_mats = [M["lampg"], M["amber"], M["lampr"], M["lampb"], M["lampg"], M["amber"], M["lampr"], M["amber"]]
for k, lm in enumerate(lamp_mats):       # warning lamp strip under the dials
    x = 0.5 + 0.105 - k * 0.03
    parts.append(obox("WarnLamp", tuple(CL_C + Vector((x - 0.5, 0, 0)) + CL_N * 0.011 - CL_UP * 0.088), (0.014, 0.01, 0.002), lm, ay=tuple(CL_UP)))

# column stalks (indicators left, wipers right) and ignition
# column shroud below the hub, between rim and cluster; the stalks leave it under the dials
SHROUD = CL_C + CL_N * 0.035 - CL_UP * 0.07
parts.append(obox("ColumnShroud", tuple(SHROUD), (0.11, 0.07, 0.05), M["black"], ay=tuple(CL_UP), bevel=0.012))
for s in (-1, 1):
    sd = Vector((s, -0.1, -0.05)).normalized()
    base = SHROUD + Vector((s * 0.055, 0, 0))
    parts.append(tube("Stalk", tuple(base + sd * 0.085), tuple(sd), 0.007, 0.17, M["black"], segs=10))
    parts.append(tube("StalkTip", tuple(base + sd * 0.18), tuple(sd), 0.011, 0.035, M["black"], segs=12))
# ignition lock right of the column (driver's right) with the key in it
parts.append(tube("Ignition", (0.28, 1.31, 1.744), (0, 0, 1), 0.014, 0.012, M["chrome"], segs=20))
parts.append(obox("IgnitionKey", (0.28, 1.31, 1.73), (0.006, 0.026, 0.02), M["black"], bevel=0.002))
parts.append(obox("IgnitionKeyHead", (0.28, 1.31, 1.717), (0.022, 0.03, 0.006), M["black"], bevel=0.004))

# --- centre stack (dash face z 1.75, everything stands proud towards the driver, -z)
def dash_knob(name, x, y, zf, r, h, ridges=20, mark=True):
    """Knurled rotary knob on a dash surface at z = zf: rubber body, grip ridges, chrome front ring, white pointer."""
    c = Vector((x, y, zf - h / 2))
    parts.append(tube(name, tuple(c), (0, 0, 1), r, h, M["rubber"], segs=24))
    for k in range(ridges):
        t = 2 * math.pi * k / ridges
        dr = Vector((math.cos(t), math.sin(t), 0))
        parts.append(obox(name + "Ridge", tuple(c + dr * r), (0.0022, 0.0022, h * 0.8), M["rubber"], ax=(-dr.y, dr.x, 0), ay=tuple(dr)))
    parts.append(torus(name + "Ring", (x, y, zf - h), (0, 0, 1), r * 0.8, 0.0014, M["chrome"], seg=24, ring=6))
    if mark:
        parts.append(box(name + "Mark", (0.0026, r * 0.5, 0.001), (x, y + r * 0.42, zf - h - 0.0006), M["label"]))

def dash_button(name, x, y, zf, w, h, label=None, depth=0.004, mat=None, label_size=0.0055):
    parts.append(box(name, (w, h, depth), (x, y, zf - depth / 2), mat or M["radio"], bevel=min(w, h) * 0.18))
    if label:
        parts.append(dash_text(name + "Label", label, x, y, zf - depth - 0.0005, label_size, M["label"]))

def frame(name, cx, cy, z, w, h, t, material, d=0.003):
    """Rectangular trim surround (four strips) in the dash plane."""
    for sy in (-1, 1):
        parts.append(box(name, (w, t, d), (cx, cy + sy * (h - t) / 2, z), material))
    for sx in (-1, 1):
        parts.append(box(name, (t, h - 2 * t, d), (cx + sx * (w - t) / 2, cy, z), material))

# side vents: round, chrome ring, vanes and a thumb tab
for s in (-1, 1):
    vx = s * 0.75
    parts.append(tube("Vent", (vx, 1.42, 1.745), (0, 0, 1), 0.05, 0.02, M["black"], segs=28))
    parts.append(torus("VentRing", (vx, 1.42, 1.735), (0, 0, 1), 0.05, 0.004, M["trim"], seg=28, ring=6))
    for k in range(5):
        hw = math.sqrt(max(0.0, 0.047 ** 2 - ((k - 2) * 0.017) ** 2))
        parts.append(box("VentVane", (0.005, hw * 2, 0.012), (vx + (k - 2) * 0.017, 1.42, 1.737), M["dash"]))
    parts.append(box("VentTab", (0.012, 0.016, 0.008), (vx, 1.42, 1.729), M["trim"], bevel=0.002))

# piano-black stack panel with a satin trim surround
parts.append(box("StackPanel", (0.42, 0.37, 0.006), (0, 1.355, 1.747), M["piano"]))
frame("StackTrim", 0, 1.355, 1.7435, 0.432, 0.382, 0.006, M["trim"])

# centre vents: two rectangular outlets, horizontal vanes, vertical aim tab, thumbwheel
for s in (-1, 1):
    vx = s * 0.1
    parts.append(box("CentreVent", (0.14, 0.07, 0.012), (vx, 1.49, 1.745), M["black"]))
    frame("CentreVentRim", vx, 1.49, 1.7375, 0.146, 0.076, 0.005, M["trim"])
    for k in range(4):
        parts.append(box("CentreVane", (0.13, 0.005, 0.014), (vx, 1.466 + k * 0.016, 1.742), M["dash"]))
    parts.append(box("CentreVentTab", (0.01, 0.022, 0.008), (vx, 1.49, 1.734), M["trim"], bevel=0.002))
    parts.append(tube("CentreVentWheel", (vx + s * 0.082, 1.49, 1.737), (1, 0, 0), 0.009, 0.006, M["rubber"], segs=12))

# hazard switch between the centre vents: black housing, red button, white triangle
parts.append(box("HazardHousing", (0.036, 0.036, 0.006), (0, 1.49, 1.742), M["black"], bevel=0.003))
parts.append(box("Hazard", (0.026, 0.026, 0.008), (0, 1.49, 1.736), M["lampr"], bevel=0.003))
for k in range(3):                       # equilateral triangle outline, side 0.014
    a0 = math.radians(90 + 120 * k); a1 = math.radians(90 + 120 * (k + 1))
    p0 = Vector((math.cos(a0), math.sin(a0), 0)) * 0.008; p1 = Vector((math.cos(a1), math.sin(a1), 0)) * 0.008
    mid = (p0 + p1) / 2; dr = (p1 - p0).normalized()
    parts.append(obox("HazardTri", (mid.x, 1.49 + mid.y, 1.7315), ((p1 - p0).length + 0.002, 0.0018, 0.001), M["label"],
                      ax=tuple(dr), ay=(-dr.y, dr.x, 0)))

# radio (double-DIN): chassis, trim frame, CD slot, LCD with station text, two knurled knobs, side buttons, 6 presets
RZ = 1.737                                              # radio front plane
parts.append(box("Radio", (0.36, 0.12, 0.01), (0, 1.37, RZ + 0.005), M["radio"], bevel=0.002))
frame("RadioTrim", 0, 1.37, RZ - 0.0015, 0.36, 0.12, 0.005, M["trim"])
parts.append(box("RadioSlotLip", (0.15, 0.012, 0.0015), (0, 1.412, RZ - 0.0008), M["black"]))
parts.append(box("RadioSlot", (0.13, 0.0035, 0.001), (0, 1.412, RZ - 0.002), M["piano"]))
dash_button("RadioEject", -0.095, 1.412, RZ, 0.018, 0.01)
parts.append(box("RadioLCD", (0.15, 0.038, 0.002), (0, 1.38, RZ - 0.001), M["lcd"]))
frame("RadioLCDRim", 0, 1.38, RZ - 0.0015, 0.156, 0.044, 0.003, M["black"])
parts.append(dash_text("RadioStation", "FM1  98.4", 0.008, 1.379, RZ - 0.0025, 0.017, M["dtext"]))
parts.append(dash_text("RadioMHz", "MHz", -0.058, 1.372, RZ - 0.0025, 0.0065, M["dtext"]))
parts.append(dash_text("RadioST", "ST", 0.06, 1.392, RZ - 0.0025, 0.0065, M["dtext"]))
for k in range(5):                                      # level meter
    parts.append(box("RadioLevel", (0.004, 0.003 + k * 0.0012, 0.0005), (0.05 - k * 0.006, 1.364 + k * 0.0006, RZ - 0.0025), M["dtext"]))
dash_knob("RadioVolume", 0.135, 1.372, RZ, 0.019, 0.014, ridges=22)
dash_knob("RadioTune", -0.135, 1.372, RZ, 0.015, 0.012, ridges=18)
parts.append(dash_text("RadioBrand", "SARI", 0.135, 1.417, RZ - 0.0006, 0.0075, M["trim"]))
parts.append(box("RadioUSB", (0.012, 0.005, 0.001), (-0.15, 1.417, RZ - 0.0006), M["piano"]))
parts.append(tube("RadioAux", (-0.125, 1.417, RZ - 0.0006), (0, 0, 1), 0.0028, 0.001, M["piano"], segs=10))
for k, lab in enumerate(("BAND", "SRC")):
    dash_button("RadioFn", 0.094, 1.39 - k * 0.019, RZ, 0.026, 0.013, lab, label_size=0.0048)
for k, lab in enumerate(("AS", "DISP")):
    dash_button("RadioFn", -0.094,1.39 - k * 0.019, RZ, 0.026, 0.013, lab, label_size=0.0048)
for k in range(6):                                      # presets 1..6, left to right as the driver sees them
    dash_button("RadioPreset", 0.12 - k * 0.048, 1.333, RZ, 0.04, 0.015, str(k + 1), label_size=0.008)

# climate panel: temperature (blue..red scale), fan speed (0..4), air distribution; A/C, recirculation, rear demist
CZ = 1.742                                              # climate panel front plane (stack panel front is 1.744)
parts.append(box("ClimatePanel", (0.36, 0.115, 0.004), (0, 1.235, CZ + 0.002), M["black"], bevel=0.002))
for k, kx in enumerate((0.11, 0.0, -0.11)):
    dash_knob("ClimateKnob", kx, 1.248, CZ, 0.021, 0.016)
    for i in range(9 if k != 1 else 5):
        n = 9 if k != 1 else 5
        th = math.radians(-120 + 240 * i / (n - 1))
        p = Vector((-math.sin(th), math.cos(th), 0))          # clockwise as the driver sees it (driver's right = -x)
        if k == 0:                                             # temperature: coloured tick scale
            m = M["lampb"] if i < 4 else (M["label"] if i == 4 else M["lampr"])
            parts.append(obox("TempTick", (kx + p.x * 0.029, 1.248 + p.y * 0.029, CZ - 0.0005), (0.003, 0.006, 0.001), m, ax=(p.y, -p.x, 0), ay=tuple(p)))
        elif k == 1:                                           # fan speed numerals
            parts.append(dash_text("FanNum", str(i), kx + p.x * 0.031, 1.248 + p.y * 0.031, CZ - 0.0005, 0.0075, M["label"]))
        else:                                                  # distribution ticks
            parts.append(obox("ModeTick", (kx + p.x * 0.029, 1.248 + p.y * 0.029, CZ - 0.0005), (0.002, 0.005, 0.001), M["label"], ax=(p.y, -p.x, 0), ay=tuple(p)))
for k, lab in enumerate(("A/C", "REC", "DEF")):
    bx = 0.07 - k * 0.07
    dash_button("ClimateButton", bx, 1.195, CZ, 0.05, 0.017, lab, label_size=0.0065)
    if k == 0:
        parts.append(box("ACLed", (0.008, 0.002, 0.001), (bx, 1.2015, CZ - 0.0045), M["led"]))

# light switch (rotary, left of the wheel) and fuse-box cover in the lower driver-side dash
dash_knob("LightSwitch", 0.84, 1.30, 1.75, 0.024, 0.018, ridges=16)
for i in range(4):
    th = math.radians(-60 + 40 * i)
    p = Vector((-math.sin(th), math.cos(th), 0))
    parts.append(obox("LightTick", (0.84 + p.x * 0.033, 1.30 + p.y * 0.033, 1.7494), (0.0025, 0.006, 0.001), M["label"], ax=(p.y, -p.x, 0), ay=tuple(p)))
parts.append(box("FuseCover", (0.17, 0.12, 0.006), (0.84, 1.13, 1.748), M["dash"], bevel=0.004))
frame("FuseGap", 0.84, 1.13, 1.7495, 0.176, 0.126, 0.004, M["black"], d=0.002)
parts.append(box("FuseClip", (0.03, 0.008, 0.004), (0.84, 1.18, 1.744), M["black"], bevel=0.001))

# passenger side: open upper tray (with receipt book and papers), embossed AIRBAG, lockable lower glovebox
parts.append(dash_text("Airbag", "AIRBAG", -0.45, 1.505, 1.7493, 0.013, M["emboss"]))
parts.append(box("TrayBack", (0.34, 0.08, 0.004), (-0.45, 1.40, 1.749), M["black"]))
parts.append(box("TrayLipTop", (0.36, 0.012, 0.03), (-0.45, 1.446, 1.736), M["trim"], bevel=0.003))
parts.append(box("TrayLipBottom", (0.36, 0.016, 0.04), (-0.45, 1.356, 1.731), M["dash"], bevel=0.004))
for sx in (-1, 1):
    parts.append(box("TraySide", (0.01, 0.09, 0.03), (-0.45 + sx * 0.175, 1.40, 1.736), M["dash"]))
parts.append(obox("ReceiptBook", (-0.38, 1.389, 1.738), (0.1, 0.05, 0.022), M["paper"], ax=(1, 0.05, 0)))
parts.append(obox("Papers", (-0.51, 1.385, 1.735), (0.13, 0.042, 0.03), M["paper"], ax=(1, -0.04, 0), ay=(0, 1, 0.25)))
parts.append(obox("PapersCover", (-0.51, 1.386, 1.725), (0.13, 0.042, 0.003), M["lampr"], ax=(1, -0.04, 0), ay=(0, 1, 0.25)))
GZ = 1.749
parts.append(box("GloveFrame", (0.48, 0.24, 0.002), (-0.5, 1.19, GZ), M["black"]))
parts.append(box("GloveLid", (0.46, 0.22, 0.012), (-0.5, 1.19, GZ - 0.007), M["dash"], bevel=0.006))
parts.append(box("GloveInset", (0.4, 0.13, 0.004), (-0.5, 1.165, GZ - 0.014), M["dash"], bevel=0.0035))
parts.append(box("GlovePocket", (0.12, 0.032, 0.002), (-0.5, 1.268, GZ - 0.0135), M["black"], bevel=0.003))
parts.append(box("GloveHandle", (0.1, 0.012, 0.008), (-0.5, 1.264, GZ - 0.017), M["trim"], bevel=0.003))
parts.append(tube("GloveLock", (-0.38, 1.268, GZ - 0.015), (0, 0, 1), 0.008, 0.006, M["chrome"], segs=16))
parts.append(box("GloveKeySlot", (0.0015, 0.008, 0.001), (-0.38, 1.268, GZ - 0.0185), M["black"]))
parts.append(box("GloveHinge", (0.42, 0.006, 0.003), (-0.5, 1.082, GZ - 0.003), M["black"]))

# dash top: the dolmus classic, a burgundy dash mat with a gold border and pompoms along the windshield edge
MAT_TOP = 1.596
parts.append(box("DashMat", (1.7, 0.006, 0.46), (0, MAT_TOP - 0.003, 2.02), M["velvet"]))
for sz in (-1, 1):
    parts.append(box("DashMatBorder", (1.7, 0.007, 0.014), (0, MAT_TOP - 0.003, 2.02 + sz * 0.223), M["gold"]))
for sx in (-1, 1):
    parts.append(box("DashMatBorder", (0.014, 0.007, 0.46), (sx * 0.843, MAT_TOP - 0.003, 2.02), M["gold"]))
for k in range(41):
    px = -0.82 + k * 0.041
    parts.append(tube("PomponString", (px, MAT_TOP - 0.004, 2.258), (0, 1, 0.5), 0.0012, 0.02, M["gold"], segs=6))
    parts.append(tube("Pompon", (px, MAT_TOP - 0.014, 2.268), (0, 1, 0), 0.011, 0.016, M["gold"] if k % 2 else M["velvet"], segs=10))
# tissue box on the passenger side
parts.append(box("TissueBox", (0.24, 0.09, 0.12), (-0.38, MAT_TOP + 0.045, 1.98), M["tissue"], bevel=0.008))
parts.append(obox("Tissue", (-0.38, MAT_TOP + 0.1, 1.98), (0.05, 0.035, 0.03), M["paper"], ax=(1, 0, 0.3), bevel=0.006))

# demister grille and speakers
for k in range(9):
    parts.append(box("Demister", (1.2, 0.004, 0.008), (0, 1.592, 2.3 + k * 0.016), M["black"]))
for s in (-1, 1):
    parts.append(tube("Speaker", (s * 0.75, 1.592, 2.33), (0, 1, 0), 0.05, 0.004, M["black"], segs=20))

# pedals (automatic: brake + accelerator) and a foot rest
parts.append(obox("BrakePedal", (0.42, 0.9, 2.28), (0.1, 0.12, 0.02), M["floor"], ay=(0, 1, 0.4), bevel=0.005))
parts.append(tube("BrakeArm", (0.42, 1.02, 2.33), (0, 1, 0.5), 0.008, 0.2, M["steel"]))
parts.append(obox("GasPedal", (0.62, 0.8, 2.38), (0.07, 0.18, 0.015), M["floor"], ay=(0, 1, 0.6), bevel=0.004))
parts.append(obox("FootRest", (0.82, 0.78, 2.3), (0.08, 0.2, 0.015), M["floor"], ay=(0, 1, 0.7)))

# coin changer (the dolmus driver's "para makinesi") on the dash top beside the cluster
parts.append(box("CoinBase", (0.18, 0.012, 0.06), (0.18, MAT_TOP + 0.006, 1.82), M["chrome"]))
for k in range(4):
    parts.append(tube("CoinTube", (0.12 + k * 0.04, MAT_TOP + 0.047, 1.82), (0, 1, 0), 0.014, 0.07, M["chrome"], segs=14))
    parts.append(tube("Coins", (0.12 + k * 0.04, MAT_TOP + 0.034, 1.82), (0, 1, 0), 0.0125, 0.04, M["amber"] if k % 2 else M["steel"], segs=14))

# nazar boncugu hanging from the rear-view mirror
parts.append(tube("NazarString", (0, 2.36, 1.56), (0, 1, 0), 0.0015, 0.16, M["black"], segs=6))
for r, l, m in ((0.035, 0.008, M["nazar"]), (0.022, 0.010, M["plate"]), (0.014, 0.012, M["nazar2"]), (0.007, 0.014, M["black"])):
    parts.append(tube("Nazar", (0, 2.255, 1.56), (0, 0, 1), r, l, m, segs=24))
# amber prayer beads (tespih) looped over the mirror beside it
for i in range(27):
    t = 2 * math.pi * i / 27
    parts.append(tube("Tespih", (-0.06 + 0.028 * math.sin(t), 2.44 - 0.07 * (1 - math.cos(t)), 1.575), (0, 0, 1), 0.0045, 0.007, M["amberbead"], segs=8))
parts.append(tube("TespihTassel", (-0.06, 2.283, 1.575), (0, 1, 0), 0.005, 0.03, M["lampr"], segs=8))

# small clip-on fan on the passenger side of the dash, aimed at the driver (blades spin in Unity)
FAN_C = Vector((-0.62, 1.72, 1.95))
FAN_D = Vector((1.12, 0.28, -0.55)).normalized()
parts.append(box("FanBase", (0.08, 0.02, 0.08), (-0.62, 1.60, 1.95), M["black"], bevel=0.005))
parts.append(tube("FanStalk", (-0.62, 1.645, 1.95), (0, 1, 0), 0.008, 0.07, M["black"]))
parts.append(tube("FanMotor", tuple(FAN_C - FAN_D * 0.045), tuple(FAN_D), 0.028, 0.05, M["black"]))
for o in (-0.02, 0.02):
    parts.append(torus("FanCage", tuple(FAN_C + FAN_D * o), tuple(FAN_D), 0.07, 0.003, M["steel"], seg=28, ring=6))
fu = FAN_D.orthogonal().normalized(); fv = FAN_D.cross(fu).normalized()
blades = [tube("FanHub", tuple(FAN_C), tuple(FAN_D), 0.014, 0.02, M["dash"])]
for k in range(3):
    t = 2 * math.pi * k / 3
    bd = fu * math.cos(t) + fv * math.sin(t)
    blades.append(obox("FanBlade", tuple(FAN_C + bd * 0.036), (0.032, 0.05, 0.003), M["dialface"], ax=tuple(FAN_D.cross(bd)), ay=tuple(bd)))
fan = join("DashFan", blades)
set_origin(fan, tuple(FAN_C))
movers.append(fan)
parts.append(box("Console", (0.32, 0.36, 0.5), (0, 0.98, 1.6), M["dash"], bevel=0.03))
parts.append(tube("GearLever", (0, 1.25, 1.55), (0, 1, -0.3), 0.012, 0.26, M["chrome"]))
parts.append(tube("GearKnob", (0, 1.38, 1.51), (1, 0, 0), 0.03, 0.06, M["black"]))
parts.append(box("CashTray", (0.3, 0.05, 0.22), (0, 1.17, 1.62), M["wood"], bevel=0.01))   # the dolmus driver's coin tray
parts.append(obox("RearViewMirror", (0, 2.48, 1.56), (0.28, 0.08, 0.02), M["black"], bevel=0.01))
parts.append(obox("Visor", (0.5, 2.62, 1.42), (0.6, 0.02, 0.22), M["ceiling"], ay=(0, 1, 0.6)))
parts.append(obox("Visor", (-0.5, 2.62, 1.42), (0.6, 0.02, 0.22), M["ceiling"], ay=(0, 1, 0.6)))
parts.append(tube("Column", (0.5, 1.428, 1.814), (0, -0.42, 0.9), 0.04, 0.34, M["black"]))
# J9: the engine sits under a cover between the front seats; the gear lever stands on it
parts.append(box("EngineCover", (0.36, 0.34, 0.8), (0, 0.79, 2.05), M["dash"], bevel=0.05))

CAB_SHIFT = js(0, 0, CAB_DZ)
for o in parts[_cab_start:] + movers:
    o.location += CAB_SHIFT

# seats: (JS x, z, width, occupants) — driver left, then a double passenger seat, then rows facing forward
SEAT_H = FLOOR_Y + 0.45
seats = []        # (name, JS point where a seated passenger's hips go)
def seat(name, x, z, w, fold=False):
    parts.append(box(name + "_Cushion", (w, 0.12, 0.48), (x, SEAT_H - 0.06, z), M["seat"], bevel=0.04))
    parts.append(obox(name + "_Back", (x, SEAT_H + 0.33, z - 0.26), (w, 0.62, 0.1), M["seat"], ay=(0, 1, -0.18), bevel=0.04))
    parts.append(obox(name + "_Head", (x, SEAT_H + 0.73, z - 0.33), (w * 0.55, 0.2, 0.09), M["seat"], ay=(0, 1, -0.18), bevel=0.03))
    parts.append(box(name + "_Trim", (w + 0.01, 0.03, 0.5), (x, SEAT_H - 0.13, z), M["seat2"]))
    parts.append(tube(name + "_Leg", (x, (FLOOR_Y + SEAT_H - 0.12) / 2, z), (0, 1, 0), 0.025, SEAT_H - 0.12 - FLOOR_Y, M["steel"]))
    if not fold:
        parts.append(tube(name + "_Grip", (x, SEAT_H + 0.68, z - 0.33), (1, 0, 0), 0.014, w * 0.7, M["chrome"]))

FRONT_Z = 1.2 + CAB_DZ
seat("Driver", 0.5, FRONT_Z, 0.5)
seat("Front", -0.45, FRONT_Z, 0.82)
seats += [("Seat_00", (-0.27, FRONT_Z)), ("Seat_01", (-0.63, FRONT_Z))]
# row 1 leaves the sliding-door area (curb side, z -0.71..0.41) free
# outer seats sit 0.62 m from the centre line so seated passengers' shoulders stay inside the 0.95 m inner wall
rows = [(0.15, [0.62, 0.17]), (-0.98, [0.62, 0.17, -0.6]), (-1.9, [0.62, 0.17, -0.6]), (-2.85, [0.64, 0.21, -0.21, -0.64])]
for z, xs in rows:
    for x in xs:
        nm = "Seat_%02d" % len(seats)
        seat(nm, x, z, 0.44)
        seats.append((nm, (x, z)))
assert len(seats) == 14, len(seats)

body = join("Body", parts)

# steering wheel: separate object, origin at the hub so Unity can turn it about the column
SW_C = (0.5, 1.5, 1.66)
SW_AX = Vector((0, 0.42, -0.9)).normalized()      # column axis pointing at the driver
sw = [torus("SWRing", SW_C, SW_AX, 0.19, 0.018, M["black"], seg=40, ring=10),
      tube("SWHub", SW_C, SW_AX, 0.055, 0.05, M["dash"]),
      # side spokes angled 30 deg down (4 and 8 o'clock) so the driver sees the dials above them
      *[obox("SWSpoke", tuple(Vector(SW_C) + sd * 0.1), (0.18, 0.03, 0.02), M["dash"], ax=tuple(sd), ay=tuple(SW_AX.cross(sd)))
        for sd in [(Vector((s, 0, 0)) * math.cos(math.radians(30)) - CL_UP * math.sin(math.radians(30))).normalized() for s in (-1, 1)]],
      obox("SWSpoke2", (0.5, 1.5 - 0.08 * 0.9, 1.66 - 0.08 * 0.42), (0.03, 0.16, 0.02), M["dash"], ax=(1, 0, 0), ay=tuple(SW_AX.cross(Vector((1, 0, 0)))))]
steering = join("SteeringWheel", sw)
set_origin(steering, SW_C)
steering.location += CAB_SHIFT

# sliding door (curb side, JS -x): outer paint, inner panel, glass
door_panel = box("DoorPanel", (0.05, DOOR[3] + 0.04, DOOR[1] + 0.02), (-HALF_W + 0.02, DOOR[2], DOOR[0]), M["paint"], bevel=0.015)
door_panel.data.materials.append(M["inner"])
inward = js(1, 0, 0)                           # JS +x (towards the cabin) in Blender space
for poly in door_panel.data.polygons:          # inward-facing side gets the interior panel material
    if poly.normal.dot(inward) > 0.5:
        poly.material_index = 1
apply_mods(door_panel)
cut(door_panel, [box("CutDoorWin", (0.3, 0.76, DOOR[1] - 0.18), (-HALF_W, 2.12, DOOR[0]), M["black"])])
door = join("Door", [
    door_panel,
    box("DoorGlass", (0.012, 0.78, DOOR[1] - 0.16), (-HALF_W + 0.02, 2.12, DOOR[0]), M["glass"]),
    box("DoorHandle", (0.05, 0.05, 0.2), (-HALF_W - 0.03, 1.65, DOOR[0] + 0.4), M["black"], bevel=0.01),
])

# wheels: origin at the hub so Unity can spin/steer them
def wheel(name, x, z):
    c = (x, 0.42, z)
    w = join(name, [torus(name, c, (1, 0, 0), 0.29, 0.13, M["tyre"], seg=40, ring=16, squash=0.85),
                    tube(name + "_Rim", c, (1, 0, 0), 0.24, 0.22, M["rim"], segs=28),
                    tube(name + "_Hub", c, (1, 0, 0), 0.085, 0.25, M["chrome"])])
    set_origin(w, c)
    return w

wheels = [wheel("Wheel_FL", 0.88, 2.35), wheel("Wheel_FR", -0.88, 2.35),
          wheel("Wheel_RL", 0.88, -2.05), wheel("Wheel_RR", -0.88, -2.05)]

root = bpy.data.objects.new("Dolmus", None)
scene.collection.objects.link(root)
for o in [body, door, steering] + wheels + movers:
    o.parent = root
for nm, (x, z) in seats:
    empty(nm, (x, SEAT_H, z), root)
empty("Seat_Driver", (0.5, SEAT_H, FRONT_Z), root)
empty("Eye_Driver", (0.5, SEAT_H + 0.88, FRONT_Z - 0.1), root)     # high cab: eye ~1.95 m above the road
empty("Eye_Passenger", (-0.22, SEAT_H + 0.74, -2.85), root)

# ---------------------------------------------------------------- export
os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=False,
    object_types={"MESH", "EMPTY"},
    apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=True,
    use_mesh_modifiers=True,
    mesh_smooth_type="FACE",
    add_leaf_bones=False,
    path_mode="AUTO",
)
print("[make_dolmus] exported", OUT)
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
    print("[make_dolmus] saved", BLEND)
