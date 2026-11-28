"""
Generic compact Turkish-street car (no brand, no logo) used for traffic and parked cars: Resources/Models/Car.
Paint is WHITE in Blender; Unity tints the "Paint" material per instance. "TailLight" glows when braking.

    blender --background --factory-startup --python-exit-code 1 --python blender/make_car.py -- --out unity/SariDolmus/Assets/Resources/Models/Car.fbx
Front faces Blender +Y, right side +X (see sdlib.py).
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
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/Car.fbx")))

sd.reset()
M = {
    "paint": sd.mat("Paint", 0xF4F4F4, .3, .25),
    "glass": sd.mat("Glass", 0x141A20, .05, .5, alpha=.45),
    "black": sd.mat("BlackPlastic", 0x1B1C1F, .6),
    "chrome": sd.mat("Chrome", 0xD8DCE2, .15, 1.0),
    "tail": sd.mat("TailLight", 0x7A0A0A, .2, emit=0xFF2010, emit_strength=.3),
    "head": sd.mat("HeadLight", 0xFFFFFF, .05, .4, emit=0xFFF4DA, emit_strength=.5),
    "amber": sd.mat("Amber", 0xFF9A1A, .2, emit=0xFF8000, emit_strength=.2),
    "tyre": sd.mat("Tyre", 0x151515, .9),
    "rim": sd.mat("Rim", 0xA8AEB5, .3, .9),
    "plate": sd.mat("Plate", 0xF4F4F4, .5),
}


def profile_body():
    """Side profile of a compact hatchback (y forward, z up), extruded across the width."""
    pts = [(-2.1, .28), (-2.15, .55), (-2.12, .95), (-1.95, 1.05), (1.25, 1.02), (1.95, .86), (2.12, .7), (2.15, .42),
           (2.05, .28), (1.55, .28), (1.47, .52), (1.05, .62), (.66, .52), (.58, .28), (-.9, .28), (-.98, .52),
           (-1.4, .62), (-1.8, .52), (-1.88, .28)]
    me = bpy.data.meshes.new("Body")
    bm = bmesh.new()
    W = 1.72
    vs = [bm.verts.new((-W / 2, y, z)) for y, z in pts]
    f = bm.faces.new(vs)
    ret = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=Vector((W, 0, 0)), verts=[e for e in ret["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = sd.link("Body", me)
    o.data.materials.append(M["paint"])
    bev = o.modifiers.new("Bevel", "BEVEL"); bev.width = .09; bev.segments = 5; bev.limit_method = "ANGLE"
    o.modifiers.new("Tri", "TRIANGULATE")
    return o


parts = [profile_body()]
# cabin (greenhouse): tapered box via scaled top verts
me = bpy.data.meshes.new("Cabin")
bm = bmesh.new()
bmesh.ops.create_cube(bm, size=1)
for v in bm.verts:
    v.co = Vector((v.co.x * (1.62 if v.co.z < 0 else 1.42), v.co.y * (2.5 if v.co.z < 0 else 1.9) + (.0 if v.co.z < 0 else -.2), v.co.z * .5 + 1.27))
bm.to_mesh(me); bm.free()
cab = sd.link("Cabin", me)
cab.data.materials.append(M["glass"])
bev = cab.modifiers.new("Bevel", "BEVEL"); bev.width = .06; bev.segments = 3
parts.append(cab)
parts.append(sd.box("Roof", (1.36, 1.7, .05), (0, -.22, 1.53), M["paint"], bevel=.02))
for s in (-1, 1):
    parts.append(sd.box("Pillar", (.06, .08, .5), (s * .7, .1, 1.27), M["paint"]))
    parts.append(sd.box("Mirror", (.16, .1, .1), (s * .93, .62, 1.08), M["black"], bevel=.02))
    parts.append(sd.box("Head", (.38, .05, .14), (s * .56, 2.12, .78), M["head"], bevel=.02))
    parts.append(sd.box("Tail", (.3, .05, .16), (s * .6, -2.13, .86), M["tail"], bevel=.02))
    parts.append(sd.box("Indicator", (.06, .04, .05), (s * .87, 1.6, .74), M["amber"]))
    parts.append(sd.box("Handle", (.02, .14, .03), (s * .87, -.2, .92), M["black"]))
parts.append(sd.box("Grille", (.8, .04, .14), (0, 2.14, .6), M["black"], bevel=.02))
parts.append(sd.box("BumperF", (1.74, .16, .2), (0, 2.12, .4), M["black"], bevel=.05))
parts.append(sd.box("BumperR", (1.74, .16, .2), (0, -2.12, .4), M["black"], bevel=.05))
parts.append(sd.box("PlateF", (.5, .01, .11), (0, 2.21, .43), M["plate"]))
parts.append(sd.box("PlateR", (.5, .01, .11), (0, -2.21, .62), M["plate"]))
body = sd.join("Body", parts)

wheels = []
for name, x, y in (("Wheel_FL", -.76, 1.31), ("Wheel_FR", .76, 1.31), ("Wheel_RL", -.76, -1.33), ("Wheel_RR", .76, -1.33)):
    c = (x, y, .31)
    t = sd.tube(name, (x - .1, y, .31), (x + .1, y, .31), .31, .31, M["tyre"], segs=24)
    r = sd.tube(name + "R", (x - .105 * (1 if x < 0 else -1) * 0 - .102, y, .31), (x + .102, y, .31), .2, .2, M["rim"], segs=18)
    w = sd.join(name, [t, r])
    sd.set_origin(w, c)
    wheels.append(w)

root = bpy.data.objects.new("Car", None)
bpy.context.scene.collection.objects.link(root)
for o in [body] + wheels:
    o.parent = root
sd.export_fbx(OUT)
print("[make_car] done")
