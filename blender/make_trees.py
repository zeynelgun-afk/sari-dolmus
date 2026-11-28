"""
Generates the three street-tree models used by CityBuilder (Resources/Models/Tree_Plane, Tree_Cypress, Tree_Palm):
plane tree (çınar), Italian cypress (servi) and date palm. Leaves are alpha-tested cards with procedurally
painted PNG textures (saved next to the FBX under Models/Textures). Unity's ModelImportRules turns materials
named Leaf*/Frond* into alpha-clipped, double-sided URP materials.

Realism pass (2026-11-28, docs/GERCEKCILIK_ARASTIRMA_2.md):
- plane tree: recursively branching crown (limbs → branches → twigs, Weber & Penn style taper and spread), leaf
  cards clustered at the twig tips and turned outwards (crown shading), mottled plane-tree bark texture, root flare
- cypress: dense flame-shaped column of small outward-facing cards around a thin core
- palm: V-folded fronds (leaflets rise from the rachis), diamond leaf-base bark texture

The baked city references these FBX sub-assets: keep object names (<Tree>_Mesh under <Tree>) and the material
set and order (plane/cypress: Bark, LeafInner, Leaf*; palm: PalmBark, Frond, Dates).

    blender --background --factory-startup --python-exit-code 1 --python blender/make_trees.py -- --outdir unity/SariDolmus/Assets/Resources/Models
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUTDIR = os.path.abspath(sd.arg("--outdir", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models")))
TEXDIR = os.path.join(OUTDIR, "Textures")
UP = Vector((0, 0, 1))
UV = "UVMap"   # Blender 5 calls a bare bmesh UV layer "Float2"; every part must use the same name before joining


def hsv(h, s, v):
    import colorsys
    return colorsys.hsv_to_rgb(h, s, v)


# ---------------------------------------------------------------- textures
def leaf_texture(name, seed, hue, size=256, leaves=150, lobed=False, fruits=0, dark=0.0):
    """Cluster of leaves on a transparent background: varied green, darker midrib, lighter sunlit leaves on top.
    `fruits`: orange discs drawn over the leaves (turunç); `dark`: lower the value (glossy evergreen leaves)."""
    rnd = random.Random(seed)
    shapes = []
    oranges = [(rnd.uniform(size * .15, size * .85), rnd.uniform(size * .15, size * .85), rnd.uniform(6, 9) * size / 256) for _ in range(fruits)]
    for _ in range(leaves):
        a = rnd.uniform(0, 2 * math.pi); r = math.sqrt(rnd.random()) * size * .43
        cx, cy = size / 2 + math.cos(a) * r, size / 2 + math.sin(a) * r
        rot = rnd.uniform(0, math.pi); L = rnd.uniform(12, 20) * size / 256; W = L * (rnd.uniform(.7, .95) if lobed else rnd.uniform(.38, .55))
        top = (cy - size / 2) / size + .5                                   # leaves near the top of the card are lit
        col = hsv(hue + rnd.uniform(-.035, .045), rnd.uniform(.42, .72), max(.08, rnd.uniform(.2, .42) + .14 * top - dark))
        shapes.append((cx, cy, math.cos(rot), math.sin(rot), L, W, col))

    def px(x, y):
        for ox, oy, r in oranges:                                           # fruit in front of the leaves
            d2 = ((x - ox) ** 2 + (y - oy) ** 2) / (r * r)
            if d2 <= 1:
                k = 1.0 - .35 * d2 + (.25 if (x - ox) < -r * .3 and (y - oy) > r * .3 else 0)   # rounded, glint up-left
                return (min(1, .95 * k), min(1, .45 * k), .05 * k, 1.0)
        for cx, cy, c, s, L, W, col in reversed(shapes):
            dx, dy = x - cx, y - cy
            u, v = dx * c + dy * s, -dx * s + dy * c
            r2 = (u / L) ** 2 + (v / W) ** 2
            if lobed:   # five shallow lobes (plane-tree leaf) on the outline
                ang = math.atan2(v, u)
                r2 /= (1 + .18 * math.cos(5 * ang)) ** 2
            if r2 <= 1:
                k = .72 if abs(v) < .9 else (1.0 - .15 * r2)                 # midrib, darker edge
                return (col[0] * k, col[1] * k, col[2] * k, 1.0)
        return (0.1, 0.2, 0.05, 0.0)
    return sd.image(name, size, size, px, os.path.join(TEXDIR, name + ".png"))


def plane_bark_texture(name, w=128, h=256, seed=4):
    """Çınar bark: flaking patches of olive-grey, cream and brown (camouflage pattern), faint vertical grain."""
    rnd = random.Random(seed)
    cells = [(rnd.uniform(0, w), rnd.uniform(0, h), rnd.choice([(.43, .42, .33), (.62, .6, .48), (.36, .33, .26), (.52, .5, .38), (.70, .67, .55)]))
             for _ in range(70)]

    def px(x, y):
        best, col, second = 1e9, None, 1e9
        for cx, cy, c in cells:
            dx = min(abs(x - cx), w - abs(x - cx)); dy = (y - cy) * .55   # wraps around the trunk, patches taller than wide
            d = dx * dx + dy * dy
            if d < best: second, best, col = best, d, c
            elif d < second: second = d
        edge = .82 if math.sqrt(second) - math.sqrt(best) < 1.6 else 1.0  # dark seams between flakes
        grain = .94 + .06 * math.sin(x * .9 + math.sin(y * .05) * 2)
        return (col[0] * edge * grain, col[1] * edge * grain, col[2] * edge * grain, 1.0)
    return sd.image(name, w, h, px, os.path.join(TEXDIR, name + ".png"))


def needle_texture(name, seed, size=256, tufts=34):
    """Pine needle tufts: thin dark blue-green strands radiating from each tuft's base, transparent between."""
    rnd = random.Random(seed)
    strands = []
    for _ in range(tufts):
        cx, cy = rnd.uniform(size * .2, size * .8), rnd.uniform(size * .2, size * .8)
        for _ in range(26):
            a = rnd.uniform(0, 2 * math.pi); L = rnd.uniform(.12, .2) * size
            v = rnd.uniform(.16, .32)
            strands.append((cx, cy, math.cos(a), math.sin(a), L, hsv(.33 + rnd.uniform(-.03, .03), rnd.uniform(.45, .65), v)))

    def px(x, y):
        for cx, cy, c, s, L, col in reversed(strands):
            dx, dy = x - cx, y - cy
            u = dx * c + dy * s
            if 0 <= u <= L and abs(-dx * s + dy * c) < 1.1:
                k = 1.0 - .3 * u / L
                return (col[0] * k, col[1] * k, col[2] * k, 1.0)
        return (0.1, 0.2, 0.05, 0.0)
    return sd.image(name, size, size, px, os.path.join(TEXDIR, name + ".png"))


def pine_bark_texture(name, w=128, h=256, seed=12):
    """Kızılçam bark: long reddish-brown plates split by dark fissures (the 'red' of red pine)."""
    rnd = random.Random(seed)
    cells = [(rnd.uniform(0, w), rnd.uniform(0, h), rnd.choice([(.50, .30, .21), (.58, .36, .24), (.42, .26, .18), (.64, .42, .29)])) for _ in range(60)]

    def px(x, y):
        best, col, second = 1e9, None, 1e9
        for cx, cy, c in cells:
            dx = min(abs(x - cx), w - abs(x - cx)); dy = (y - cy) * .35   # tall plates
            d = dx * dx + dy * dy
            if d < best: second, best, col = best, d, c
            elif d < second: second = d
        edge = .45 if math.sqrt(second) - math.sqrt(best) < 2.2 else 1.0
        return (col[0] * edge, col[1] * edge, col[2] * edge, 1.0)
    return sd.image(name, w, h, px, os.path.join(TEXDIR, name + ".png"))


def palm_bark_texture(name, w=96, h=192):
    """Date palm trunk: diamond pattern of old leaf bases."""
    def px(x, y):
        u = (x / w * 6) % 1; v = (y / h * 10 + (x / w * 6 // 1) * .5) % 1
        d = abs(u - .5) + abs(v - .5)
        base = .42 + .12 * (1 - d)
        seam = .7 if d > .44 else 1.0
        return (base * .78 * seam, base * .62 * seam, base * .45 * seam, 1)
    return sd.image(name, w, h, px, os.path.join(TEXDIR, name + ".png"))


def frond_texture(name, seed, w=64, h=256):
    rnd = random.Random(seed)

    def px(x, y):
        t = y / h
        cx = w / 2
        if abs(x - cx) < 1.4:
            return (.45, .38, .18, 1)                      # rachis
        reach = (w * .48) * min(1, (1 - t) * 3 + .2)       # leaflets shorten towards the tip
        dx = abs(x - cx)
        if dx < reach and ((y + dx * .95) % 6) < 4.2:
            g = .27 + .15 * ((y * 7 + x * 3) % 11) / 11
            return (g * .5, g, g * .32, 1)
        return (.1, .2, .05, 0)
    return sd.image(name, w, h, px, os.path.join(TEXDIR, name + ".png"))


# ---------------------------------------------------------------- geometry
def crown_normals(me, centre_of, radial=.85, lift=.35):
    """Foliage shading trick: point the cards' normals away from the crown centre (plus a little up) instead of
    along each flat card, so the crown lights like one leafy volume (bright top and sun side, darker underneath)
    rather than a pile of randomly lit cards. `centre_of(co)` gives the centre for a vertex."""
    normals = []
    for poly in me.polygons:
        fn = poly.normal.copy()
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            r = co - centre_of(co)
            r = (r.normalized() if r.length > 1e-4 else Vector((0, 0, 1))) + Vector((0, 0, lift))
            r.normalize()
            if fn.dot(r) < 0: fn = -fn
            normals.append((fn * (1 - radial) + r * radial).normalized())
    me.normals_split_custom_set(normals)


def oriented_cards(name, items, material, seed, centre_of=None):
    """Leaf cards [(pos, normal, size)]: each quad faces roughly `normal`, randomly spun about it.
    With `centre_of`, the card normals are bent outwards from the crown (crown_normals)."""
    rnd = random.Random(seed)
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new(UV)   # one shared name, or the joined mesh gets two UV sets and leaves sample (0,0)
    for pos, n, size in items:
        n = (n + Vector((rnd.uniform(-.35, .35), rnd.uniform(-.35, .35), rnd.uniform(-.2, .35)))).normalized()
        t = n.cross(UP)
        if t.length < 1e-3: t = Vector((1, 0, 0))
        t.normalize(); b = n.cross(t).normalized()
        a = rnd.uniform(0, 2 * math.pi)
        t, b = t * math.cos(a) + b * math.sin(a), b * math.cos(a) - t * math.sin(a)
        s = size / 2
        vs = [bm.verts.new(pos + t * sx * s + b * sy * s) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        f = bm.faces.new(vs)
        for loop, (u, v) in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
            loop[uv].uv = (u, v)
    bm.to_mesh(me); bm.free()
    if centre_of is not None: crown_normals(me, centre_of)
    o = sd.link(name, me)
    o.data.materials.append(material)
    return o


def blob(name, centre, scale, material, subdiv=2):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(centre), verts=bm.verts)
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    o = sd.link(name, me)
    o.data.materials.append(material)
    return o


def uv_cylinder(o, repeat_v=1.0):
    """Cylindrical UVs for bark tubes (u around, v along height)."""
    me = o.data
    layer = me.uv_layers.get(UV) or me.uv_layers.new(name=UV)
    uvl = layer.data
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            u = (math.atan2(co.y, co.x) / (2 * math.pi)) % 1
            uvl[li].uv = (u, co.z / 2.0 * repeat_v)


def finish(name, parts):
    obj = sd.join(name + "_Mesh", parts)
    root = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(root)
    obj.parent = root
    sd.export_fbx(os.path.join(OUTDIR, name + ".fbx"))


def grow(parts, tips, base, direction, length, radius, depth, rnd, bark, centre):
    """Recursive branch: tapered tube, then 2-3 children spreading away from the parent and the crown centre."""
    end = base + direction * length
    parts.append(sd.tube("Branch", base, end, radius, radius * .62, bark, segs=8 if depth > 1 else 6))
    if depth == 0:
        tips.append((end, direction))
        return
    kids = 3 if depth == 2 else rnd.choice((2, 3))
    out = (end - centre); out.z = 0
    out = out.normalized() if out.length > 1e-3 else Vector((1, 0, 0))
    for k in range(kids):
        a = 2 * math.pi * k / kids + rnd.uniform(-.5, .5)
        side = Vector((math.cos(a), math.sin(a), 0))
        d = (direction * 1.0 + side * .75 + out * .45 + UP * (.25 if depth == 2 else .1)).normalized()
        grow(parts, tips, end, d, length * rnd.uniform(.62, .78), radius * .62, depth - 1, rnd, bark, centre)


# ---------------------------------------------------------------- plane tree (çınar)
sd.reset()
bark = sd.mat("Bark", 0xFFFFFF, .95, image=plane_bark_texture("BarkPlane"))
inner = sd.mat("LeafInner", 0x2B4B20, 1.0)
leaf = sd.mat("LeafPlane", 0xFFFFFF, .8, image=leaf_texture("LeafPlane", 11, .25, lobed=True))
rnd = random.Random(3)
trunk_top = Vector((.12, .06, 3.1))
trunk = sd.tube("Trunk", (0, 0, 0), trunk_top, .34, .22, bark, segs=12)
uv_cylinder(trunk, 1.5)
parts = [trunk, sd.tube("RootFlare", (0, 0, 0), (0, 0, .45), .5, .33, bark, segs=12)]
inner_parts = []
tips = []
centre = Vector((0, 0, 5.2))
for k in range(4):   # main limbs
    a = k * math.pi / 2 + rnd.uniform(-.35, .35)
    d = Vector((math.cos(a) * .55, math.sin(a) * .55, 1)).normalized()
    grow(parts, tips, trunk_top, d, 1.9, .2, 2, rnd, bark, centre)
for p in parts:
    if p.name.startswith("Branch"): uv_cylinder(p, 1.5)
# leaves: clusters at every twig tip, cards facing out of the crown
items = []
for tip, d in tips:
    n_cards = 18                                     # denser, smaller cards: finer silhouette
    for _ in range(n_cards):
        off = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-.6, .9))) * .85
        pos = tip + d * .35 + off
        outward = (pos - centre); outward.z *= .6
        items.append((pos, outward.normalized(), rnd.uniform(.6, 1.0)))
for tip, d in tips[::3]:   # sparse dark fill so the crown is not see-through in the middle
    inner_parts.append(blob("Inner", tip - d * .3, (.38, .38, .32), inner, 2))
finish("Tree_Plane", parts + inner_parts + [oriented_cards("Leaves", items, leaf, 7, centre_of=lambda co: centre)])

# ---------------------------------------------------------------- cypress (servi)
sd.reset()
bark = sd.mat("Bark", 0x4E3B2C, .95)
inner = sd.mat("LeafInner", 0x1F331A, 1.0)
leaf = sd.mat("LeafCypress", 0xFFFFFF, .85, image=leaf_texture("LeafCypress", 21, .3, leaves=220))
rnd = random.Random(9)
parts = [sd.tube("Trunk", (0, 0, 0), (0, 0, 2.0), .16, .1, bark)]
parts.append(blob("Inner", (0, 0, 4.6), (.5, .5, 3.4), inner, 3))
items = []
for i in range(16):   # flame-shaped column: widest a third of the way up, pointed top
    t = i / 15
    z = 1.3 + t * 7.0
    r = .95 * math.sin(math.pi * min(1, t * .85 + .1)) ** .8 * (1 - t * .55) + .12
    for k in range(24):
        a = rnd.uniform(0, 2 * math.pi); rr = r * rnd.uniform(.6, 1.05)
        pos = Vector((math.cos(a) * rr, math.sin(a) * rr, z + rnd.uniform(-.25, .25)))
        items.append((pos, Vector((math.cos(a), math.sin(a), .3)).normalized(), rnd.uniform(.55, .9)))
finish("Tree_Cypress", parts + [oriented_cards("Leaves", items, leaf, 9, centre_of=lambda co: Vector((0, 0, co.z - .4)))])

# ---------------------------------------------------------------- date palm
sd.reset()
palmbark = sd.mat("PalmBark", 0xFFFFFF, .95, image=palm_bark_texture("BarkPalm"))
frond = sd.mat("Frond", 0xFFFFFF, .8, image=frond_texture("Frond", 5))
nuts = sd.mat("Dates", 0x5A3D22, .7)
parts = []
prev = Vector((0, 0, 0))
for i in range(1, 9):                       # gently curved trunk
    z = i * .875
    p = Vector((.012 * z * z, 0, z))
    seg = sd.tube("Trunk", prev, p, .27 - i * .012, .26 - (i + 1) * .012, palmbark, segs=12)
    uv_cylinder(seg, 3.0)
    parts.append(seg)
    prev = p
top = prev
rnd = random.Random(8)
me = bpy.data.meshes.new("Fronds")
bm = bmesh.new()
uv = bm.loops.layers.uv.new(UV)
for i in range(18):
    a = i * 2.4 + rnd.uniform(-.15, .15)
    droop = .13 + rnd.uniform(0, .1) + (i % 3) * .03
    L, W = 3.9 + rnd.uniform(-.4, .3), 1.35
    d = Vector((math.cos(a), math.sin(a), 0))
    side = Vector((-d.y, d.x, 0))
    rows = []
    for k in range(15):
        t = k / 14 * L
        centre_pt = top + d * t + Vector((0, 0, .55 * t - droop * t * t))
        w = W * (1 - k / 15) / 2
        fold = Vector((0, 0, w * .45))           # V-fold: leaflets rise from the rachis
        rows.append((bm.verts.new(centre_pt - side * w + fold), bm.verts.new(centre_pt), bm.verts.new(centre_pt + side * w + fold), k / 14))
    for k in range(14):
        l0, c0, r0, v0 = rows[k]; l1, c1, r1, v1 = rows[k + 1]
        for (a0, b0, b1, a1), (u0, u1) in (((l0, c0, c1, l1), (0, .5)), ((c0, r0, r1, c1), (.5, 1))):
            f = bm.faces.new((a0, b0, b1, a1))
            for loop, (u, v) in zip(f.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
                loop[uv].uv = (u, v)
bm.to_mesh(me); bm.free()
fo = sd.link("Fronds", me)
fo.data.materials.append(frond)
parts.append(fo)
for i in range(8):
    a = i * .8
    parts.append(blob("Dates", top + Vector((math.cos(a) * .26, math.sin(a) * .26, -.28 - (i % 2) * .1)), (.13, .13, .2), nuts, 1))
finish("Tree_Palm", parts)

# ---------------------------------------------------------------- turunç (bitter orange, Adana's street tree)
# short trunk, dense round evergreen crown of dark glossy leaves, orange fruit all over the outside
sd.reset()
bark = sd.mat("Bark", 0x6B5F52, .9)
inner = sd.mat("LeafEvergreenInner", 0x1E3518, 1.0)
leaf = sd.mat("LeafEvergreenTurunc", 0xFFFFFF, .85, image=leaf_texture("LeafTurunc", 31, .29, leaves=210, fruits=7, dark=.06))
fruit = sd.mat("Fruit", 0xF07A10, .35)
rnd = random.Random(17)
R, C = 1.75, Vector((0, 0, 3.2))
parts = [sd.tube("Trunk", (0, 0, 0), (0, .03, 1.7), .13, .1, bark, segs=10)]
for k in range(3):   # short scaffold limbs into the crown
    a = k * 2.1 + .3
    parts.append(sd.tube("Branch", (0, .03, 1.65), C + Vector((math.cos(a) * .9, math.sin(a) * .9, -.2)), .08, .04, bark, segs=6))
parts.append(blob("Inner", C, (R * .82, R * .82, R * .72), inner, 3))
items = []
for i in range(300):   # cards on the crown shell, facing out; slightly flattened bottom
    v = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(0, 1))).normalized()
    if v.z < -.55: v.z = -.55 + rnd.uniform(0, .2)
    r = R * rnd.uniform(.82, 1.02)
    pos = C + Vector((v.x * r, v.y * r, v.z * r * .85))
    items.append((pos, v, rnd.uniform(.55, .85)))
parts.append(oriented_cards("Leaves", items, leaf, 13, centre_of=lambda co: C))
for i in range(46):   # oranges just outside the leaves
    v = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(0, 1) * .8)).normalized()
    if v.z < -.6: continue
    parts.append(blob("Fruit", C + Vector((v.x, v.y, v.z * .85)) * (R * 1.0), (.065, .065, .065), fruit, 1))
finish("Tree_Turunc", parts)

# ---------------------------------------------------------------- kızılçam (Turkish red pine, Pinus brutia)
# tall, slightly leaning reddish trunk, near-horizontal branches high up, needle tufts in irregular layered clumps
sd.reset()
bark = sd.mat("Bark", 0xFFFFFF, .95, image=pine_bark_texture("BarkPine"))
inner = sd.mat("LeafEvergreenInner", 0x1A2C1A, 1.0)
leaf = sd.mat("LeafEvergreenPine", 0xFFFFFF, .9, image=needle_texture("LeafPine", 41))
rnd = random.Random(23)
mid = Vector((.25, .1, 5.5)); top = Vector((.45, .15, 11.0))
parts = [sd.tube("Trunk", (0, 0, 0), mid, .32, .22, bark, segs=12), sd.tube("Trunk", mid, top, .22, .08, bark, segs=10)]
for p in parts: uv_cylinder(p, 2.5)
items, inner_parts = [], []
def clump(c, n, spread, up_bias):
    for _ in range(n):
        off = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-.35, .5))) * spread
        nrm = (off + Vector((0, 0, up_bias))).normalized()
        items.append((c + off, nrm, rnd.uniform(.8, 1.25)))
    if rnd.random() < .5: inner_parts.append(blob("Inner", c, (spread * .55, spread * .55, spread * .3), inner, 1))
for i in range(9):   # branch whorls from 6 m up, longer lower down (umbrella-ish crown of older trees)
    t = i / 8
    z = 6.0 + t * 4.6
    a = i * 2.39 + rnd.uniform(-.3, .3)
    L = 2.6 - t * 1.4 + rnd.uniform(-.3, .3)
    base = Vector((.25 + .2 * t, .1, z))
    d = Vector((math.cos(a), math.sin(a), .18 + t * .3)).normalized()
    end = base + d * L
    b = sd.tube("Branch", base, end, .1 - t * .04, .03, bark, segs=6); uv_cylinder(b, 1.0); parts.append(b)
    clump(end, 16, 1.0, .8)
    clump(base + d * L * .55, 9, .7, .9)
clump(top + Vector((0, 0, .3)), 18, 1.0, 1.0)
parts += inner_parts
parts.append(oriented_cards("Leaves", items, leaf, 29, centre_of=lambda co: Vector((.4, .1, co.z - 1.2))))   # each layer lit from above
finish("Tree_Pine", parts)
print("[make_trees] done")
