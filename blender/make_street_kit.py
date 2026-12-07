"""
Street furniture for the real map, replacing the code-built boxes (World/StreetKit.cs places them):
    Lamp            street lamp: plinth, tapered pole, swan-neck arm, flat LED head with an emissive lens
    TL_Body, TL_R, TL_Y, TL_G   traffic signal head on its post (lenses separate: Unity switches their materials)
    BusStop, BusStopRoute       glass shelter with the name strip, citylight, bench, bin and the "DURAK" sign pole;
                                the line plate (İTİMAT 4) under the sign board
    Bin, Bench, Sign_Crossing, PowerPole, Kiosk   extra street dressing (litter bin, bench, pedestrian crossing sign,
                                concrete electricity pole, büfe)
Frame (Blender): +y = the part's front (Unity +z), +x right, z up; origin on the ground (sidewalk top) at the base.
Lamp: the arm reaches over the road along +y. Traffic light: lenses face +y (the approaching drivers). Bus stop: the
StopModel frame, x along the kerb (travel direction), +y from the sidewalk towards the road, kerb at y = 1.4.
Material names are roles (Unity swaps in its own materials): KPole KLampHead KLampLens KTLPole KTLHousing KLens KPost
KRoofM KBlue KStopGlass KWood KBin KAdLight KAd KWhite KDark KConcrete KMetal KInsul KKiosk KSign KAwning KPane.

    blender -b --factory-startup --python-exit-code 1 --python blender/make_street_kit.py -- [--out <fbx>] [--blend <blend>]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bpy  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/StreetKit.fbx")))
BLEND = sd.arg("--blend")

sd.reset()
R = {k: sd.mat(k, c, r, m) for k, c, r, m in (
    ("KPole", 0x3B4048, .45, .6), ("KLampHead", 0x5A6068, .4, .5), ("KLampLens", 0xFFF3C8, .2, 0),
    ("KTLPole", 0x2B2E33, .5, .6), ("KTLHousing", 0x16181B, .6, 0), ("KLens", 0x3A0A08, .2, 0),
    ("KPost", 0x3B4048, .45, .6), ("KRoofM", 0xD9DCDF, .6, .3), ("KBlue", 0x1E5FB4, .55, 0), ("KStopGlass", 0x9FB6C8, .05, .3),
    ("KWood", 0x8A5A35, .7, 0), ("KBin", 0x2F5A3A, .6, .2), ("KAdLight", 0xF4F6F8, .2, 0), ("KAd", 0xD23A2A, .5, 0),
    ("KWhite", 0xF4F4F0, .6, 0), ("KDark", 0x1D1F24, .6, 0), ("KConcrete", 0xB8B4AA, .9, 0), ("KMetal", 0x6E7378, .4, .7),
    ("KInsul", 0xE8E8E0, .3, 0), ("KKiosk", 0xF2EFE6, .7, 0), ("KSign", 0xC8302A, .5, 0), ("KAwning", 0x2B5FA8, .8, 0),
    ("KPane", 0x5D6F82, .05, .6))}
parts = []


def part(name, fn):
    k = sd.KitMesh(R, uv_m=1.0)
    fn(k)
    k.build(name)
    parts.append((name, k.tris()))


def lamp(k):
    k.prism((0, 0, 0), "z", .15, .5, 8, "KPole", caps=(False, True), phase=math.pi / 8)
    k.prism((0, 0, .5), "z", .085, 5.95, 8, "KPole", caps=(False, False), r1=.062, phase=math.pi / 8)
    # swan neck: three straight pieces bending over the road
    pts = [(0, 0, 6.45), (0, .18, 6.72), (0, .55, 6.84), (0, 1.0, 6.82)]
    for a, b in zip(pts, pts[1:]):
        tube(k, a, b, .045, "KPole")
    # LED head: flat body, tapered nose, lens underneath
    x0, x1, y0, y1, z0, z1 = -.17, .17, .85, 1.62, 6.7, 6.8
    k.box(x0, x1, y0, y1, z0, z1, "KLampHead", skip="z-")
    k.quad((x0, y0, z0), (x1, y0, z0), (x1, y0 + .06, z0 - .03), (x0, y0 + .06, z0 - .03), "KLampHead", (0, -1, -1))
    k.quad((x0, y0 + .06, z0 - .03), (x1, y0 + .06, z0 - .03), (x1, y1 - .04, z0 - .03), (x0, y1 - .04, z0 - .03), "KLampLens", (0, 0, -1))
    k.quad((x0, y1, z0), (x1, y1, z0), (x1, y1 - .04, z0 - .03), (x0, y1 - .04, z0 - .03), "KLampHead", (0, 1, -1))
    for s in (-1, 1):
        x = s * .17
        k.quad((x, y0, z0), (x, y1, z0), (x, y1 - .04, z0 - .03), (x, y0 + .06, z0 - .03), "KLampHead", (s, 0, 0))


def tube(k, a, b, r, role, segs=6):
    """Straight tube a→b (no caps) built from quads around the segment."""
    from mathutils import Vector
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    u = d.orthogonal().normalized(); v = d.cross(u)
    ring = lambda c, i: c + (u * math.cos(2 * math.pi * i / segs) + v * math.sin(2 * math.pi * i / segs)) * r
    for i in range(segs):
        q = [ring(a, i), ring(a, i + 1), ring(b, i + 1), ring(b, i)]
        mid = (q[0] + q[1] + q[2] + q[3]) / 4
        out = mid - (a + b) / 2; out -= d * out.dot(d)
        k.quad(*q, role, out)


def tl_body(k):
    k.prism((0, 0, 0), "z", .1, .12, 8, "KTLPole", caps=(False, True), phase=math.pi / 8)
    k.prism((0, 0, .12), "z", .06, 2.9, 8, "KTLPole", caps=(False, False), phase=math.pi / 8)
    k.box(-.17, .17, -.12, .12, 3.0, 4.0, "KTLHousing")
    k.box(-.3, .3, -.16, -.12, 2.86, 4.14, "KTLHousing", skip="y+")      # backplate
    k.rect_y(-.3, .3, 2.86, 4.14, -.12, "KTLHousing")
    for zc in (3.82, 3.51, 3.2):   # hoods over the lenses
        top0, top1 = zc + .125, zc + .1
        k.quad((-.125, .12, top0), (.125, .12, top0), (.125, .34, top1), (-.125, .34, top1), "KTLHousing", (0, 0, 1))
        k.quad((-.125, .12, top0), (.125, .12, top0), (.125, .34, top1), (-.125, .34, top1), "KTLHousing", (0, 0, -1))
        for s in (-1, 1):
            x = s * .125
            k.face([(x, .12, top0), (x, .34, top1), (x, .12, zc - .02)], "KTLHousing", (s, 0, 0))
            k.face([(x, .12, top0), (x, .34, top1), (x, .12, zc - .02)], "KTLHousing", (-s, 0, 0))


def lens(zc):
    return lambda k: k.prism((0, .118, zc), "y", .1, .022, 10, "KLens", caps=(False, True))


def bus_stop(k):
    for x in (.45, 2.2, 3.95):
        k.prism((x, -1.3, 0), "z", .045, 2.42, 8, "KPost", caps=(False, False), phase=math.pi / 8)
    k.box(.3, 4.1, -1.42, .38, 2.42, 2.5, "KRoofM")
    k.box(.3, 4.1, .38, .43, 2.19, 2.5, "KBlue", skip="y-")            # name strip (the stop's name at y .44)
    for x0, x1 in ((.48, 2.17), (2.23, 3.92)):
        k.box(x0, x1, -1.33, -1.31, .3, 2.3, "KStopGlass", skip="z-z+x-x+")
    k.box(.44, .46, -1.27, -.12, .3, 2.3, "KStopGlass", skip="z-z+y-y+")
    k.box(3.9, 4.06, -1.33, -.07, .2, 2.25, "KPost")                    # citylight
    for s in (-1, 1):
        x = 3.98 + s * .081
        k.quad((x, -1.25, .35), (x, -.15, .35), (x, -.15, 2.12), (x, -1.25, 2.12), "KAdLight", (s, 0, 0))
        k.quad((x + s * .004, -1.1, .66), (x + s * .004, -.3, .66), (x + s * .004, -.3, 1.56), (x + s * .004, -1.1, 1.56), "KAd", (s, 0, 0))
    for y0, y1 in ((-1.26, -1.13), (-1.11, -.98), (-.96, -.84)):          # bench slats, backrest, legs
        k.box(1.1, 3.3, y0, y1, .43, .48, "KWood", skip="z-")
    for z0, z1 in ((.58, .7), (.74, .86)):
        k.box(1.1, 3.3, -1.29, -1.25, z0, z1, "KWood")
    for x in (1.3, 3.1):
        k.box(x - .03, x + .03, -1.25, -.86, 0, .43, "KPost", skip="z-")
    k.prism((-1.1, -.6, 0), "z", .18, .62, 10, "KBin", caps=(False, True))
    k.prism((-1.1, -.6, .62), "z", .19, .07, 10, "KPost", caps=(False, True))
    k.prism((-.4, .9, 0), "z", .04, 2.8, 8, "KPost", caps=(False, True), phase=math.pi / 8)
    k.box(-.42, -.38, .6, 1.2, 2.3, 2.8, "KBlue")                       # "DURAK" board, faces -x (oncoming drivers)


def bus_stop_route(k):
    k.box(-.415, -.385, .6, 1.2, 2.0, 2.24, "KWhite")


def bin_(k):
    k.prism((0, 0, 0), "z", .045, .55, 6, "KPost", caps=(False, False))
    k.prism((0, -.02, .45), "z", .2, .55, 10, "KBin", caps=(True, False), r1=.22)
    k.prism((0, -.02, 1.0), "z", .225, .05, 10, "KPost", caps=(True, True))


def bench(k):
    for y0, y1 in ((-.22, -.1), (-.08, .04), (.06, .18)):
        k.box(-.9, .9, y0, y1, .44, .48, "KWood", skip="z-")
    for z0, z1 in ((.56, .68), (.72, .84)):
        k.box(-.9, .9, -.3, -.26, z0, z1, "KWood")
    for x in (-.75, .75):
        k.box(x - .03, x + .03, -.22, .18, 0, .44, "KPost", skip="z-")
        k.box(x - .03, x + .03, -.3, -.24, .4, .86, "KPost", skip="z-")


def sign_crossing(k):
    """Turkish 'yaya geçidi' sign: blue square, white triangle, dark walking figure."""
    k.prism((0, 0, 0), "z", .035, 2.95, 8, "KPost", caps=(False, True), phase=math.pi / 8)
    k.box(-.3, .3, .03, .06, 2.3, 2.9, "KBlue")
    y = .065
    k.face([(-.24, y, 2.38), (.24, y, 2.38), (0, y, 2.82)], "KWhite", (0, 1, 0))
    y2 = .07
    for x0, x1, z0, z1 in ((-.18, .18, 2.42, 2.45), (-.03, .03, 2.52, 2.66)):    # zebra line, body
        k.rect_y(x0, x1, z0, z1, y2, "KDark")
    k.face([(-.025, y2, 2.53), (-.07, y2, 2.45), (-.04, y2, 2.45)], "KDark", (0, 1, 0))     # legs
    k.face([(.025, y2, 2.53), (.04, y2, 2.45), (.07, y2, 2.45)], "KDark", (0, 1, 0))
    k.face([(-.03, y2, 2.68), (.03, y2, 2.68), (.03, y2, 2.73), (-.03, y2, 2.73)], "KDark", (0, 1, 0))   # head
    k.box(-.3, .3, -.0, .03, 2.3, 2.9, "KMetal", skip="y+")


def power_pole(k):
    """Concrete electricity pole with a cross-arm and three insulators (wires: StreetKit.cs, between poles)."""
    k.prism((0, 0, 0), "z", .14, 9.0, 8, "KConcrete", caps=(False, True), r1=.085, phase=math.pi / 8)
    k.box(-.85, .85, -.05, .05, 8.35, 8.45, "KMetal")
    k.box(-.04, .04, -.04, .04, 7.7, 8.36, "KMetal", skip="z-z+")
    for x in (-.75, 0.0, .75):
        k.prism((x, 0, 8.45), "z", .035, .14, 6, "KInsul", caps=(False, True))


def kiosk(k):
    """Büfe: a small booth with a service window, a counter, an awning and a sign board on the roof."""
    x0, x1, y0, y1, h = -1.3, 1.3, -1.0, 1.0, 2.6
    k.wall_with_holes(x0, x1, 0, h, y1, [(-.9, .9, 1.0, 2.0)], "KKiosk", reveal=.05)
    k.rect_y(-.9, .9, 1.0, 2.0, y1 - .05, "KPane")
    k.rect_y(x0, x1, 0, h, y0, "KKiosk", back=True)
    k.quad((x0, y0, 0), (x0, y1, 0), (x0, y1, h), (x0, y0, h), "KKiosk", (-1, 0, 0))
    k.quad((x1, y0, 0), (x1, y1, 0), (x1, y1, h), (x1, y0, h), "KKiosk", (1, 0, 0))
    k.rect_y(-.4, .4, 0, 2.0, y0 - .001, "KDark", back=True)            # back door
    k.box(x0 - .1, x1 + .1, y0 - .1, y1 + .15, h, h + .12, "KWhite")
    k.box(-1.0, 1.0, y1, y1 + .35, .95, 1.0, "KWhite", skip="y-")       # counter
    k.quad((-1.25, y1, 2.25), (1.25, y1, 2.25), (1.25, y1 + .9, 2.0), (-1.25, y1 + .9, 2.0), "KAwning", (0, .3, 1))
    k.quad((-1.25, y1, 2.25), (1.25, y1, 2.25), (1.25, y1 + .9, 2.0), (-1.25, y1 + .9, 2.0), "KAwning", (0, -.3, -1))
    k.box(-1.25, 1.25, y1 + .89, y1 + .91, 1.85, 2.0, "KAwning", skip="z+")
    k.box(-1.2, 1.2, -.05, .05, h + .12, h + .72, "KSign")              # sign board (text: StreetKit.cs)


part("Lamp", lamp)
part("TL_Body", tl_body)
part("TL_R", lens(3.82))
part("TL_Y", lens(3.51))
part("TL_G", lens(3.2))
part("BusStop", bus_stop)
part("BusStopRoute", bus_stop_route)
part("Bin", bin_)
part("Bench", bench)
part("Sign_Crossing", sign_crossing)
part("PowerPole", power_pole)
part("Kiosk", kiosk)

for n, t in parts:
    print(f"[make_street_kit] {n}: {t} tris")
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_street_kit] exported", OUT)
