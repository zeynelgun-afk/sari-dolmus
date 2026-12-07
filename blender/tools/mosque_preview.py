"""
Preview of whole mosques assembled by blender/mosque_layout.py from the parts of make_mosque.py (no Unity needed).

    blender -b <Mosque.blend> --python-exit-code 1 --python blender/tools/mosque_preview.py -- <ABSOLUTE_out_prefix> [footprints.json]

footprints.json (optional): [{"name": ..., "pts": [[x, z], ...], "key": int}, ...] in game metres; default: three
rectangles 14 x 14, 20 x 16 and 28 x 22 m (long side along the qibla) laid out side by side. Writes
<prefix>_<view>.png. The qibla is taken as game -z (south) here so the views are easy to read.
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import mosque_layout as ML  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
prefix = argv[0]
sc = bpy.context.scene
library = {o.name: o for o in sc.objects if o.type == "MESH"}
for o in library.values():
    o.hide_render = True
    o.hide_viewport = True


def rect(cx, cz, w, d):
    return [(cx - w / 2, cz - d / 2), (cx + w / 2, cz - d / 2), (cx + w / 2, cz + d / 2), (cx - w / 2, cz + d / 2)]


if len(argv) > 1 and argv[1]:
    fps = json.load(open(argv[1], encoding="utf-8"))
    qibla = tuple(fps[0].get("qibla", (0, -1)))
else:
    fps = [dict(name="14x14", pts=rect(-45, 0, 14, 14), key=11),
           dict(name="16x20", pts=rect(0, 0, 16, 20), key=12),
           dict(name="22x28", pts=rect(52, 0, 22, 28), key=13)]
    qibla = (0.0, -1.0)

mat_ground = bpy.data.materials.new("Ground"); mat_ground.diffuse_color = (.42, .40, .36, 1)
mat_ground.use_nodes = True; mat_ground.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.30, .29, .26, 1)
mat_line = bpy.data.materials.new("Line"); mat_line.use_nodes = True
mat_line.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.9, .15, .1, 1)

allx, allz = [], []
total = {}
for fp in fps:
    pts = [tuple(p) for p in fp["pts"]]
    L = ML.layout(pts, qibla, key=fp.get("key", 0), free=lambda x, z, r: True)
    tris = 0
    for p in L["parts"]:
        if p["band"] == 2:
            continue
        src = library[p["p"]]
        o = bpy.data.objects.new(p["p"] + "_i", src.data)
        sc.collection.objects.link(o)
        o.location = (p["x"], p["z"], p["y"])
        o.rotation_euler = (0, 0, -math.radians(p["yaw"]))
        o.scale = (p["sx"], p["sz"], p["sy"])
        tris += sum(len(f.vertices) - 2 for f in src.data.polygons)
    far = sum(sum(len(f.vertices) - 2 for f in library[p["p"]].data.polygons) for p in L["parts"] if p["band"] != 1)
    total[fp["name"]] = (tris, far, len(L["parts"]))
    print("[mosque_preview]", fp["name"], "near tris", tris, "far tris", far, json.dumps(L["info"], ensure_ascii=False))
    # footprint outline (red) on the ground
    for i in range(len(pts)):
        a, b = Vector((*pts[i], 0)), Vector((*pts[(i + 1) % len(pts)], 0))
        me = bpy.data.meshes.new("ln")
        d = (b - a); n = Vector((-d.y, d.x, 0)).normalized() * .12
        me.from_pydata([(a.x - n.x, a.y - n.y, .02), (b.x - n.x, b.y - n.y, .02), (b.x + n.x, b.y + n.y, .02), (a.x + n.x, a.y + n.y, .02)], [], [(0, 1, 2, 3)])
        ob = bpy.data.objects.new("ln", me); ob.data.materials.append(mat_line); sc.collection.objects.link(ob)
    allx += [p[0] for p in pts]; allz += [p[1] for p in pts]

cx, cz = (min(allx) + max(allx)) / 2, (min(allz) + max(allz)) / 2
span = max(max(allx) - min(allx), max(allz) - min(allz)) + 40
bpy.ops.mesh.primitive_plane_add(size=span * 3, location=(cx, cz, 0))
bpy.context.object.data.materials.append(mat_ground)

sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE"
sc.render.resolution_x, sc.render.resolution_y = 1400, 800
world = bpy.data.worlds.new("W"); sc.world = world; world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (.62, .72, .86, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 1.2
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sc.collection.objects.link(sun)
sun.data.energy = 4.0
sun.rotation_euler = (math.radians(50), 0, math.radians(35))
try:
    sc.view_settings.view_transform = "AgX"
except Exception:
    pass
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam


def shot(name, eye, target, lens=35):
    cam.location = Vector(eye)
    d = Vector(target) - cam.location
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    sc.render.filepath = prefix + "_" + name + ".png"
    bpy.ops.render.render(write_still=True)
    print("[mosque_preview] wrote", sc.render.filepath)


views = [v for v in (argv[2].split(",") if len(argv) > 2 else ["front", "back", "aerial", "street", "top"])]
mid = Vector((cx, cz, 10))
if "front" in views:      # from the entrance side (north, +z game = +y Blender)
    shot("front", (cx + 25, cz + 115, 22), mid, 32)
if "back" in views:       # from the qibla side, low
    shot("back", (cx - 40, cz - 110, 14), mid, 32)
if "aerial" in views:
    shot("aerial", (cx + 70, cz + 85, 75), (cx, cz, 5), 30)
if "top" in views:
    shot("top", (cx, cz + .01, 160), (cx, cz, 0), 30)
if "street" in views:     # pedestrian eye height near the middle mosque's portico
    shot("street", (cx + 14, cz + 34, 1.7), (cx, cz, 12), 24)
if "porch" in views:      # close look at the middle footprint's portico from the entrance side, a little above
    shot("porch", (8, 27, 7), (0, 6, 4), 28)
if "corner" in views:
    shot("corner", (-22, -26, 16), (0, 0, 9), 30)
for k, v in total.items():
    print("[mosque_preview] total", k, "near tris %d far tris %d parts %d" % v)
