"""
Sample layouts of the park kit and the garden-wall kit, rendered for a look (no Unity needed).

    blender -b <ParkKit.blend|GardenKit.blend> --python-exit-code 1 --python blender/tools/kit_preview.py -- <ABSOLUTE_prefix> park|garden

The garden scene also follows the run rule of docs/BAHCE_DUVARI.md (`wall_run` below): segments of ~2 m scaled to fill
the run exactly, piers at both ends and (railing types) at every joint, gates cut out with their own posts.
"""
import math
import os
import sys

import bpy
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
prefix, scene_name = argv[0], argv[1]
sc = bpy.context.scene
lib = {o.name: o for o in sc.objects if o.type == "MESH"}
for o in lib.values():
    o.hide_render = True
tris = {}


def put(name, x, y, z=0.0, rot=0.0, s=(1, 1, 1)):
    """rot: degrees about z (Blender; the part's +y turns towards (-sin, cos))."""
    o = bpy.data.objects.new(name + "_i", lib[name].data)
    sc.collection.objects.link(o)
    o.location = (x, y, z)
    o.rotation_euler = (0, 0, math.radians(rot))
    o.scale = s
    tris[name] = tris.get(name, 0) + sum(len(f.vertices) - 2 for f in lib[name].data.polygons)
    return o


def mat(name, rgb):
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = .9
    return m


def slab(x0, x1, y0, y1, z0, z1, m):
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.object; o.scale = (x1 - x0, y1 - y0, z1 - z0); o.data.materials.append(m)
    return o


GRASS = mat("grass", (.16, .30, .09)); ASPH = mat("asph", (.07, .07, .075)); WALK = mat("walk", (.45, .44, .42))
PLASTER = [mat("pl1", (.75, .62, .45)), mat("pl2", (.70, .72, .66)), mat("pl3", (.80, .70, .62))]
WIN = mat("win", (.12, .16, .2))


def fence_run(part, post, a, b, seg_len, gate=None):
    """Repeating fence along a -> b (Blender x, y): segments scaled to fill, a closing post; gate = (t, part, width)."""
    ax, ay = a; bx, by = b
    L = math.hypot(bx - ax, by - ay); dx, dy = (bx - ax) / L, (by - ay) / L
    rot = math.degrees(math.atan2(dy, dx))                # part x along the run, +y to its left
    cuts = [(0, L)]
    if gate:
        t, gpart, gw = gate
        cuts = [(0, t - gw / 2), (t + gw / 2, L)]
        put(gpart, ax + dx * t, ay + dy * t, rot=rot)
    for s0, s1 in cuts:
        n = max(1, round((s1 - s0) / seg_len)); sl = (s1 - s0) / n
        for i in range(n):
            c = s0 + sl * (i + .5)
            put(part, ax + dx * c, ay + dy * c, rot=rot, s=(sl / seg_len, 1, 1))
        put(post, ax + dx * s1, ay + dy * s1, rot=rot)


def park():
    slab(-60, 80, -40, 60, -.05, 0, GRASS)
    # playground 18 x 14 m, rubber tiles, low fence with a gate on the front (-y) side
    put("Park_Tile", 0, 0, s=(16, 12, 1))
    W, D = 18, 14
    fence_run("Park_Fence", "Park_FencePost", (-9, -7), (9, -7), 2.0, gate=(9, "Park_FenceGate", 1.2))
    fence_run("Park_Fence", "Park_FencePost", (9, -7), (9, 7), 2.0)
    fence_run("Park_Fence", "Park_FencePost", (9, 7), (-9, 7), 2.0)
    fence_run("Park_Fence", "Park_FencePost", (-9, 7), (-9, -7), 2.0)
    put("Park_PlayTower", -3.5, 2.2)
    put("Park_Swing", 4.5, 3.6)
    put("Park_Seesaw", 4.5, -2.3)
    put("Park_SpringRider", -5.5, -4.0, rot=20)
    put("Park_SpringRider", -3.6, -4.6, rot=-15)
    put("Park_Roundabout", 0.3, -3.0)
    put("Park_Sandpit", -6.6, 4.6, s=(2.6, 2.6, 1))
    for x in (-5, 0, 5):
        put("Park_Bench", x, -8.6)
    put("Park_Bin", -2.5, -8.8)
    put("Park_Bin", 2.5, -8.8)
    put("Park_Lamp", -9.5, -9.0); put("Park_Lamp", 9.5, -9.0); put("Park_Lamp", 9.5, 7.6)
    put("Park_FitWalker", 13, -3, rot=90)
    put("Park_FitWalker", 13, 0, rot=90)
    put("Park_FitBars", 12.6, 3.5)
    # five-a-side pitch 18 x 30 with a 3 m wire fence (20 x 32), goals, lines
    cx, cy = 42, 8
    put("Park_Court", cx, cy, s=(18, 30, 1))
    fence_run("Park_WireFence", "Park_WirePost", (cx - 10, cy - 16), (cx + 10, cy - 16), 3.0, gate=(4, "Park_WireGate", 1.3))
    fence_run("Park_WireFence", "Park_WirePost", (cx + 10, cy - 16), (cx + 10, cy + 16), 3.0)
    fence_run("Park_WireFence", "Park_WirePost", (cx + 10, cy + 16), (cx - 10, cy + 16), 3.0)
    fence_run("Park_WireFence", "Park_WirePost", (cx - 10, cy + 16), (cx - 10, cy - 16), 3.0)
    put("Park_Goal", cx, cy - 15, rot=180)
    put("Park_Goal", cx, cy + 15)
    for x0, y0, x1, y1 in ((-9, -15, 9, -15), (-9, 15, 9, 15), (-9, -15, -9, 15), (9, -15, 9, 15), (-9, 0, 9, 0)):
        L = math.hypot(x1 - x0, y1 - y0)
        put("Park_Line", cx + (x0 + x1) / 2, cy + (y0 + y1) / 2, rot=0 if y0 == y1 else 90, s=(L + .08, .08, 1))
    # half basketball court beside it
    put("Park_Court", 66, 8, s=(12, 14, 1))
    put("Park_Hoop", 66, 14.0, rot=180)


def wall_run(kind, x0, x1, y, gates=(), rot=0.0, ox=0.0, oy=0.0):
    """Garden wall along x0..x1 at y (scene frame, then rotated by rot about (ox, oy)): ~2 m segments scaled to fill,
    piers at the ends and at gates; railing types get a pier at every joint, solid ones every ~6 m."""
    seg = {"a": "Garden_WallRail", "b": "Garden_WallStone", "c": "Garden_WallSolid", "d": "Garden_WallLow"}[kind]
    pierp = {"a": "Garden_Pier", "b": "Garden_PierStone", "c": "Garden_Pier", "d": "Garden_PierLow"}[kind]
    every = {"a": 1, "b": 1, "c": 3, "d": 3}[kind]
    r = math.radians(rot)
    face = rot + 180.0                                    # parts' +y towards the street (scene -y)
    def P(x, yy):
        return ox + (x - ox) * math.cos(r) - (yy - oy) * math.sin(r), oy + (x - ox) * math.sin(r) + (yy - oy) * math.cos(r)
    pieces, s = [], x0
    for gx, gpart, gw in sorted(gates):
        pieces.append((s, gx - gw / 2 - .2)); s = gx + gw / 2 + .2
        put(gpart, *P(gx, y), rot=face)
        for e in (gx - gw / 2 - .2, gx + gw / 2 + .2):
            put(pierp, *P(e, y), rot=face)
    pieces.append((s, x1))
    for a, b in pieces:
        if b - a < .6:
            continue
        n = max(1, round((b - a) / 2.0)); L = (b - a) / n
        put(pierp, *P(a, y), rot=face); put(pierp, *P(b, y), rot=face)
        for i in range(n):
            put(seg, *P(a + L * (i + .5), y), rot=face, s=(L / 2.0, 1, 1))
            if i and i % every == 0:
                put(pierp, *P(a + L * i, y), rot=face)


def block(x0, x1, y0, y1, h, m):
    slab(x0, x1, y0, y1, 0, h, m)
    for fl in range(1, int(h // 3)):
        for x in [x0 + 1.5 + 3.4 * i for i in range(int((x1 - x0 - 2) // 3.4))]:
            slab(x, x + 1.3, y0 - .02, y0 + .01, fl * 3 + .9, fl * 3 + 2.3, WIN)


def garden():
    slab(-45, 45, -30, -6.2, -.05, 0, ASPH)          # road
    slab(-45, 45, -6.2, -3.4, 0, .15, WALK)          # sidewalk (kerb at -6.2, 2.8 m)
    slab(-45, 45, -3.4, 30, -.05, .0, GRASS)         # gardens
    block(-30, -14, 0, 12, 15.6, PLASTER[0]); block(-10, 6, 1.5, 13, 18.6, PLASTER[1]); block(10, 26, 0, 12, 12.6, PLASTER[2])
    yw = -3.2                                        # wall line 0.2 m behind the sidewalk edge
    # block 1: (a) plastered low wall + railing, pedestrian gate opposite the entrance, name plate, hedge + flowers inside
    wall_run("a", -32, -12, yw, gates=[(-22, "Garden_Gate", 1.1)])
    put("Garden_NamePlate", -23.25, yw - .2, 1.0, rot=180)
    for x in (-30, -28, -26):
        put("Garden_Hedge", x, yw + .8)
    put("Garden_Flowerbed", -17, -1.8); put("Garden_Flowerbed", -15, -1.8)
    # block 2: (b) stone + wrought iron, car gate and pedestrian gate
    wall_run("b", -12, 8, yw, gates=[(-6, "Garden_GateCar", 3.0), (1, "Garden_Gate", 1.1)])
    # side wall between blocks 1 and 2: (d) low wall back to the building line, hedge along it
    wall_run("d", yw, 0, -12, rot=90, ox=-12, oy=-12)
    # block 3: (c) solid wall on the left half, (d) low wall + hedge on the right half
    wall_run("c", 8, 17, yw, gates=[(13, "Garden_Gate", 1.1)])
    wall_run("d", 17, 28, yw)
    for x in (18.5, 20.5, 22.5, 24.5, 26.5):
        put("Garden_Hedge", x, yw + .55)


def net_preview():
    """PNet as an alpha-clipped diamond mesh (10 cells per metre on the kit's metre UVs), as Unity should do it."""
    m = bpy.data.materials.get("PNet")
    if m is None:
        return
    n = 128
    img = bpy.data.images.new("net", n, n, alpha=True)
    px = []
    for y in range(n):
        for x in range(n):
            u, v = (x + y) % (n // 10 * 1 or 1), (x - y) % (n // 10 or 1)
            wire = min(u, (n // 10) - u) < 1.2 or min(v, (n // 10) - v) < 1.2
            px += [.75, .76, .78, 1.0 if wire else 0.0]
    img.pixels = px
    nt = m.node_tree; b_ = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img
    nt.links.new(t.outputs["Color"], b_.inputs["Base Color"]); nt.links.new(t.outputs["Alpha"], b_.inputs["Alpha"])
    if hasattr(m, "surface_render_method"):
        m.surface_render_method = "DITHERED"
    m.blend_method = "CLIP" if hasattr(m, "blend_method") else None


net_preview()
{"park": park, "garden": garden}[scene_name]()

sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE"
sc.render.resolution_x, sc.render.resolution_y = 1400, 800
world = bpy.data.worlds.new("W"); sc.world = world; world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (.62, .72, .86, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 1.2
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sc.collection.objects.link(sun)
sun.data.energy = 4.0; sun.rotation_euler = (math.radians(45), 0, math.radians(-30))
try:
    sc.view_settings.view_transform = "AgX"
except Exception:
    pass
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam


def shot(name, eye, target, lens=35):
    cam.location = Vector(eye); cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    sc.render.filepath = prefix + "_" + name + ".png"
    bpy.ops.render.render(write_still=True)
    print("[kit_preview] wrote", sc.render.filepath)


if scene_name == "park":
    shot("playground", (16, -24, 13), (0, 0, 0), 30)
    shot("playground_eye", (-2, -13, 1.6), (0, 2, 1.0), 26)
    shot("pitch", (25, -22, 16), (46, 8, 0), 28)
else:
    shot("street", (-2, -22, 6), (-6, 0, 1), 28)
    shot("eye", (-20, -5.2, 1.6), (-8, -3.2, 1.0), 30)
    shot("right", (24, -12, 3), (16, -2, 1), 30)
print("[kit_preview] tris by part:", tris, "total", sum(tris.values()))
