"""
Generic light commercial vehicles for traffic variety (no brand, no logo), the two most common on Turkish streets
besides cars and taxis:
    --kind van     high-roof panel van ("panelvan"): Resources/Models/Van
    --kind pickup  single-cab light truck with an open, railed bed ("kamyonet"): Resources/Models/Pickup
Same contract as make_car.py: paint WHITE ("Paint", tinted per instance in Unity), "TailLight" glows when braking,
wheels Wheel_FL/FR/RL/RR, front = Blender +Y, right = +X.

    blender --background --factory-startup --python-exit-code 1 --python blender/make_van.py -- --kind van --out unity/SariDolmus/Assets/Resources/Models/Van.fbx
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
KIND = sd.arg("--kind", "van")
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models", "Van.fbx" if KIND == "van" else "Pickup.fbx")))

sd.reset()
M = {
    "paint": sd.mat("Paint", 0xF4F4F4, .3, .25),
    "glass": sd.mat("Glass", 0x141A20, .05, .5, alpha=.45),
    "black": sd.mat("BlackPlastic", 0x1B1C1F, .6),
    "tail": sd.mat("TailLight", 0x7A0A0A, .2, emit=0xFF2010, emit_strength=.3),
    "head": sd.mat("HeadLight", 0xFFFFFF, .05, .4, emit=0xFFF4DA, emit_strength=.5),
    "amber": sd.mat("Amber", 0xFF9A1A, .2, emit=0xFF8000, emit_strength=.2),
    "tyre": sd.mat("Tyre", 0x151515, .9),
    "rim": sd.mat("Rim", 0xA8AEB5, .3, .9),
    "plate": sd.mat("Plate", 0xF4F4F4, .5),
    "bed": sd.mat("BedFloor", 0x3A3936, .8),
    "steel": sd.mat("Steel", 0x8C9096, .4, .7),
}


def extrude_profile(name, pts, width, material, bevel=.06):
    """Side profile (y forward, z up) extruded symmetrically across the width."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    vs = [bm.verts.new((-width / 2, y, z)) for y, z in pts]
    f = bm.faces.new(vs)
    ret = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=Vector((width, 0, 0)), verts=[e for e in ret["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = sd.link(name, me)
    o.data.materials.append(material)
    if bevel > 0:
        b = o.modifiers.new("Bevel", "BEVEL"); b.width = bevel; b.segments = 4; b.limit_method = "ANGLE"
    o.modifiers.new("Tri", "TRIANGULATE")
    return o


def arch(y, r=.36, z0=.3):
    """Wheel-arch cut-out points along the sill, front to back."""
    return [(y + r + .04, z0), (y + r * .85, z0 + r * .7), (y, z0 + r), (y - r * .85, z0 + r * .7), (y - r - .04, z0)]


W = 1.84
YF, YR = 1.42, -1.52          # axle positions
parts = []
if KIND == "van":
    L2 = 2.3
    pts = [(-L2, .32), (-L2 - .02, .62), (-L2, 1.82), (-L2 + .1, 1.92), (1.0, 1.92), (1.22, 1.86), (1.92, 1.12), (2.2, 1.0),
           (L2 + .03, .8), (L2 + .03, .42), (L2 - .08, .3)] + arch(YF) + arch(YR)
    pts.append((-L2 + .1, .3))
    parts.append(extrude_profile("Body", pts, W, M["paint"]))
    # windscreen on the slope (1.22,1.86)->(1.92,1.12): plane tilted 44° back
    parts.append(sd.box("Windscreen", (1.62, .03, 1.0), (0, 1.585, 1.5), M["glass"], rot=(math.radians(44), 0, 0)))
    for s in (-1, 1):
        parts.append(sd.box("DoorWin", (.03, .72, .5), (s * (W / 2 + .005), .78, 1.42), M["glass"]))
        parts.append(sd.box("SlideRail", (.03, 1.5, .03), (s * (W / 2 + .01), -.55, 1.48), M["black"]))
        parts.append(sd.box("Mirror", (.2, .1, .16), (s * (W / 2 + .1), 1.25, 1.35), M["black"], bevel=.02))
        parts.append(sd.box("Head", (.4, .05, .16), (s * .6, L2 + .03, .88), M["head"], bevel=.02))
        parts.append(sd.box("Tail", (.12, .05, .5), (s * .82, -L2 - .02, 1.0), M["tail"], bevel=.02))
        parts.append(sd.box("Indicator", (.06, .04, .05), (s * .9, 1.85, .82), M["amber"]))
        parts.append(sd.box("Handle", (.02, .14, .03), (s * (W / 2 + .01), .4, 1.05), M["black"]))
    parts.append(sd.box("RearSplit", (.02, .03, 1.3), (0, -L2 - .02, 1.15), M["black"]))   # twin rear doors
    for s in (-1, 1):
        parts.append(sd.box("RearWin", (.62, .03, .36), (s * .42, -L2 - .02, 1.55), M["glass"]))
    parts.append(sd.box("Grille", (1.1, .04, .2), (0, L2 + .04, .66), M["black"], bevel=.02))
    parts.append(sd.box("BumperF", (W, .18, .24), (0, L2 + .04, .42), M["black"], bevel=.05))
    parts.append(sd.box("BumperR", (W, .18, .22), (0, -L2 - .03, .42), M["black"], bevel=.05))
    parts.append(sd.box("PlateF", (.5, .01, .11), (0, L2 + .14, .44), M["plate"]))
    parts.append(sd.box("PlateR", (.5, .01, .11), (0, -L2 - .13, .6), M["plate"]))
else:
    # cab: short bonnet + upright cab; bed behind on a ladder frame
    L2 = 2.55
    cab_back = .35
    pts = [(cab_back, .62), (cab_back, 1.86), (cab_back + .1, 1.9), (1.2, 1.9), (1.36, 1.84), (1.9, 1.2), (2.35, 1.05),
           (L2 + .03, .85), (L2 + .03, .42), (L2 - .08, .3)] + arch(YF + .25)
    pts += [(.5, .3), (.45, .62)]
    parts.append(extrude_profile("Body", pts, W, M["paint"]))
    parts.append(sd.box("Windscreen", (1.62, .03, .9), (0, 1.61, 1.52), M["glass"], rot=(math.radians(40), 0, 0)))
    parts.append(sd.box("BackWin", (1.3, .03, .36), (0, cab_back - .015, 1.58), M["glass"]))
    for s in (-1, 1):
        parts.append(sd.box("DoorWin", (.03, .75, .48), (s * (W / 2 + .005), .9, 1.5), M["glass"]))
        parts.append(sd.box("Mirror", (.2, .1, .16), (s * (W / 2 + .1), 1.35, 1.4), M["black"], bevel=.02))
        parts.append(sd.box("Head", (.38, .05, .15), (s * .6, L2 + .03, .9), M["head"], bevel=.02))
        parts.append(sd.box("Indicator", (.06, .04, .05), (s * .9, 2.2, .85), M["amber"]))
        parts.append(sd.box("Handle", (.02, .14, .03), (s * (W / 2 + .01), .55, 1.1), M["black"]))
        # bed side boards (drop sides) with a steel rail on top
        parts.append(sd.box("BedSide", (.05, 2.6, .42), (s * (W / 2 - .02), -1.0, .98), M["paint"], bevel=.01))
        parts.append(sd.box("BedRail", (.06, 2.6, .05), (s * (W / 2 - .02), -1.0, 1.22), M["steel"]))
        parts.append(sd.box("Tail", (.1, .05, .22), (s * .78, -2.33, .62), M["tail"], bevel=.02))
        for y in (-.3, -1.0, -1.7):
            parts.append(sd.box("Stake", (.07, .07, .44), (s * (W / 2 - .02), y, .98), M["steel"]))
    parts.append(sd.box("Headboard", (W, .06, .7), (0, .28, 1.1), M["steel"]))
    parts.append(sd.box("BedFloor", (W - .04, 2.62, .06), (0, -1.0, .78), M["bed"]))
    parts.append(sd.box("Tailgate", (W, .05, .42), (0, -2.3, .98), M["paint"], bevel=.01))
    parts.append(sd.box("Frame", (1.0, 2.7, .2), (0, -.95, .62), M["black"]))
    for s in (-1, 1):   # rear fenders over the twin rear wheels
        parts.append(sd.box("Fender", (.3, .86, .06), (s * (W / 2 - .14), YR, .74), M["black"]))
    parts.append(sd.box("Grille", (1.0, .04, .22), (0, L2 + .04, .7), M["black"], bevel=.02))
    parts.append(sd.box("BumperF", (W, .18, .24), (0, L2 + .04, .42), M["black"], bevel=.05))
    parts.append(sd.box("BumperR", (W, .1, .1), (0, -2.36, .5), M["steel"]))
    parts.append(sd.box("PlateF", (.5, .01, .11), (0, L2 + .14, .44), M["plate"]))
    parts.append(sd.box("PlateR", (.5, .01, .11), (0, -2.42, .5), M["plate"]))
body = sd.join("Body", parts)

wheels = []
yf = YF + (.25 if KIND == "pickup" else 0)
for name, x, y in (("Wheel_FL", -.8, yf), ("Wheel_FR", .8, yf), ("Wheel_RL", -.8, YR), ("Wheel_RR", .8, YR)):
    c = (x, y, .33)
    t = sd.tube(name, (x - .11, y, .33), (x + .11, y, .33), .33, .33, M["tyre"], segs=24)
    r = sd.tube(name + "R", (x - .112, y, .33), (x + .112, y, .33), .2, .2, M["rim"], segs=18)
    w = sd.join(name, [t, r])
    sd.set_origin(w, c)
    wheels.append(w)

root = bpy.data.objects.new("Van" if KIND == "van" else "Pickup", None)
bpy.context.scene.collection.objects.link(root)
for o in [body] + wheels:
    o.parent = root
sd.export_fbx(OUT)
print("[make_van] done", KIND, OUT)
