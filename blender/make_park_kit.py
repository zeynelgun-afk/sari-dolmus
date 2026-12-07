"""
Playground and sports kit for the parks of the real map (OSM leisure=playground / park / pitch areas, drawn as plain
grass so far). Output: Resources/Models/ParkKit.fbx, one mesh object per part, all at the origin. docs/PARK_TAKIMI.md
has the sizes, roles and the placement rule proposal.

Part frame (Blender): origin on the ground at the part's centre, +y = its front (Unity +z), x to the right, z up.
Turkish municipal park style: painted steel in 3-4 colours, plastic slide and panels, rubber tiles.
Material names are roles (Unity swaps in its own materials; FBX colours are only for the preview):
    PPaintA PPaintB PPaintC PPaintD (painted steel / plastic colours: red, yellow, blue, green by default)
    PPlastic (slide, roof)  PSteel (galvanised grey)  PWhite (goals, backboard)  PDark (seats, rubber parts, tyres)
    PWood (bench slats, sandpit kerb)  PConcrete  PRubber (safety tiles)  PSand  PCourt (court surface)  PNet (nets and wire mesh: alpha
    cut-out texture in Unity, UVs in metres)  PLine (court lines)  PLamp (lantern glass, emissive at night)

    blender -b --factory-startup --python-exit-code 1 --python blender/make_park_kit.py -- [--out <fbx>] [--blend <blend>]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/ParkKit.fbx")))
BLEND = sd.arg("--blend")

sd.reset()
R = {
    "PPaintA": sd.mat("PPaintA", 0xD8342C, .45), "PPaintB": sd.mat("PPaintB", 0xF2B705, .45), "PPaintC": sd.mat("PPaintC", 0x1F6FC0, .45),
    "PPaintD": sd.mat("PPaintD", 0x2E9A4A, .45), "PPlastic": sd.mat("PPlastic", 0xF6C324, .3), "PSteel": sd.mat("PSteel", 0x9EA4A8, .4, .7),
    "PWhite": sd.mat("PWhite", 0xF2F2EE, .4), "PDark": sd.mat("PDark", 0x2B2B2D, .7), "PWood": sd.mat("PWood", 0x9A6B3F, .7),
    "PConcrete": sd.mat("PConcrete", 0xBDB8AE, .9), "PRubber": sd.mat("PRubber", 0xB4432F, .95), "PSand": sd.mat("PSand", 0xE2CF9F, 1.0),
    "PNet": sd.mat("PNet", 0xDDDDDD, .6), "PLine": sd.mat("PLine", 0xF4F4F0, .6), "PLamp": sd.mat("PLamp", 0xFFF2CC, .2, 0, 0xFFE6A8, 2.0),
    "PCourt": sd.mat("PCourt", 0x3E8E4A, .9),
}
parts = []


def part(name, fn):
    k = sd.KitMesh(R, uv_m=1.0)
    fn(k)
    k.build(name)
    parts.append((name, k.tris()))


def tube(k, a, b, r, role, segs=6, caps=(False, False)):
    """Round tube from a to b (any direction)."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    u = d.orthogonal().normalized(); v = d.cross(u)
    ring = lambda c: [c + (u * math.cos(2 * math.pi * i / segs) + v * math.sin(2 * math.pi * i / segs)) * r for i in range(segs)]
    ra, rb = ring(a), ring(b)
    for i in range(segs):
        j = (i + 1) % segs
        k.quad(ra[i], ra[j], rb[j], rb[i], role, ((ra[i] + ra[j]) / 2 - a))
    if caps[0]: k.face(ra, role, -d)
    if caps[1]: k.face(rb, role, d)


def dquad(k, a, b, c, d, role, n):
    """Two-sided quad (thin panels seen from both sides)."""
    k.quad(a, b, c, d, role, n)
    k.quad(a, b, c, d, role, tuple(-x for x in n))


def bar(k, x0, x1, y0, y1, z0, z1, role, skip="z-"):
    k.box(x0, x1, y0, y1, z0, z1, role, skip=skip)


# ---------- playground ----------
def play_tower(k):
    """Tower (deck 1.2 m) with roof, panels, slide to +x, ladder to -x. Footprint about 5.2 x 1.6 m (+ 1.5 m run-out)."""
    h, s = 1.2, .6
    for x in (-s, s):
        for y in (-s, s):
            bar(k, x - .05, x + .05, y - .05, y + .05, 0, 2.5, "PPaintC")
    bar(k, -s - .05, s + .05, -s - .05, s + .05, h - .06, h, "PPaintB", skip="")              # deck
    # roof: four-sided pyramid in plastic, eaves at 2.45
    e, top = .85, 3.15
    c = (0, 0, top)
    for p0, p1, n in (((-e, -e), (e, -e), (0, -1)), ((e, -e), (e, e), (1, 0)), ((e, e), (-e, e), (0, 1)), ((-e, e), (-e, -e), (-1, 0))):
        k.face([(p0[0], p0[1], 2.45), (p1[0], p1[1], 2.45), c], "PPaintA", (n[0], n[1], .8))
        k.face([(p0[0], p0[1], 2.45), (p1[0], p1[1], 2.45), c], "PPaintA", (-n[0], -n[1], -.8))
    # side panels (front / back), with a round window cut as a darker disc
    for y, n in ((-s, -1), (s, 1)):
        dquad(k, (-s, y, h), (s, y, h), (s, y, h + .85), (-s, y, h + .85), "PPaintD", (0, n, 0))
        k.face([(math.cos(a) * .22, y + n * .01, h + .45 + math.sin(a) * .22) for a in [i * math.pi / 4 for i in range(8)]], "PPaintB", (0, n, 0))
    # rails on the ladder side
    bar(k, -s - .03, -s + .03, -s, s, h + .8, h + .86, "PPaintA", skip="")
    # slide: trough from the deck edge (+x) down to 0.3 m, then a short run-out
    x0, x1, x2, z1 = s, 3.0, 3.6, .3
    w = .3
    pts = [(x0, h), (x1, z1), (x2, z1)]
    for (ax, az), (bx, bz) in zip(pts, pts[1:]):
        k.quad((ax, -w, az), (bx, -w, bz), (bx, w, bz), (ax, w, az), "PPlastic", (az - bz, 0, bx - ax))       # bed
        k.quad((ax, -w, az - .05), (bx, -w, bz - .05), (bx, w, bz - .05), (ax, w, az - .05), "PPlastic", (bz - az, 0, ax - bx))
        for y in (-w, w):
            dquad(k, (ax, y, az - .05), (bx, y, bz - .05), (bx, y, bz + .25), (ax, y, az + .25), "PPlastic", (0, 1 if y > 0 else -1, 0))
    for y in (-w, w):
        bar(k, x2 - .2, x2 - .15, y - .03, y + .03, 0, z1, "PPaintC")
    # ladder: two rails, five rungs
    lx0, lx1 = -s, -1.55
    for y in (-.3, .3):
        tube(k, (lx1, y, 0), (lx0, y, h + .9), .03, "PPaintC")
    for i in range(1, 6):
        t = i / 6
        x, z = lx1 + (lx0 - lx1) * t, h * t
        tube(k, (x, -.3, z), (x, .3, z), .022, "PSteel", segs=4)


def swing(k):
    """Double swing: steel A-frames at x = +-1.6, top beam at 2.3 m, two flat rubber seats on chains (seat 0.45 m)."""
    for x in (-1.6, 1.6):
        for y in (-.9, .9):
            tube(k, (x, y, 0), (x, 0, 2.32), .045, "PPaintA")
        bar(k, x - .03, x + .03, -.5, .5, 1.0, 1.05, "PPaintA", skip="")
    tube(k, (-1.7, 0, 2.35), (1.7, 0, 2.35), .055, "PPaintB", caps=(True, True))
    for x in (-.75, .75):
        for cx in (x - .2, x + .2):                                                             # chains
            bar(k, cx - .012, cx + .012, -.012, .012, .47, 2.33, "PSteel", skip="z-z+")
        bar(k, x - .25, x + .25, -.1, .1, .43, .47, "PDark", skip="")


def seesaw(k):
    """Seesaw: pivot stand, 3 m beam at 0.55 m, seats and handles at both ends."""
    k.face([(-.25, -.2, 0), (.25, -.2, 0), (0, -.2, .55)], "PPaintC", (0, -1, 0))
    k.face([(-.25, .2, 0), (.25, .2, 0), (0, .2, .55)], "PPaintC", (0, 1, 0))
    k.quad((-.25, -.2, 0), (0, -.2, .55), (0, .2, .55), (-.25, .2, 0), "PPaintC", (-1, 0, .5))
    k.quad((.25, -.2, 0), (0, -.2, .55), (0, .2, .55), (.25, .2, 0), "PPaintC", (1, 0, .5))
    bar(k, -1.5, 1.5, -.08, .08, .52, .62, "PPaintB", skip="")
    for s in (-1, 1):
        bar(k, s * 1.5 - .2 * s - .2, s * 1.5 - .2 * s + .2, -.18, .18, .62, .67, "PDark", skip="z-")
        tube(k, (s * 1.05, -.18, .62), (s * 1.05, -.18, .95), .02, "PPaintA", segs=4)
        tube(k, (s * 1.05, .18, .62), (s * 1.05, .18, .95), .02, "PPaintA", segs=4)
        tube(k, (s * 1.05, -.2, .95), (s * 1.05, .2, .95), .022, "PPaintA", segs=4)
        bar(k, s * 1.45 - .12, s * 1.45 + .12, -.15, .15, 0, .12, "PDark", skip="z-")          # bumper tyre


def spring_rider(k):
    """Spring rider (yaylı oyuncak): base plate, coil spring, a little horse with handles. Faces +y."""
    bar(k, -.3, .3, -.3, .3, 0, .04, "PDark", skip="z-")
    for i in range(6):
        z = .04 + i * .065
        k.prism((0, (.02 if i % 2 else -.02), z), "z", .12, .05, 8, "PSteel", caps=(False, i == 5))
    k.prism((0, -.42, .62), "y", .2, .84, 8, "PPaintA", caps=(True, True), phase=math.pi / 8)     # body along y
    bar(k, -.11, .11, .32, .52, .66, 1.02, "PPaintA", skip="z-")                                  # neck + head
    bar(k, -.1, .1, .45, .72, .88, 1.02, "PPaintA", skip="")
    for x in (-.06, .06):
        k.face([(x - .03, .48, 1.02), (x + .03, .48, 1.02), (x, .5, 1.12)], "PPaintA", (0, 1, .2))
    tube(k, (-.22, .38, .95), (.22, .38, .95), .02, "PPaintB", segs=4, caps=(True, True))           # handles
    bar(k, -.17, .17, -.25, .12, .81, .86, "PDark", skip="z-")                                     # seat
    for x in (-.24, .24):
        bar(k, x - .06, x + .06, .05, .2, .38, .45, "PPaintB", skip="")                            # foot rests


def roundabout(k):
    """Roundabout (dönence): 1.8 m disc at 0.3 m, centre post, four handle bars."""
    k.prism((0, 0, .22), "z", .9, .08, 16, "PPaintC", caps=(False, True))
    k.prism((0, 0, 0), "z", .12, .22, 8, "PSteel", caps=(False, False))
    k.prism((0, 0, .3), "z", .05, .55, 6, "PPaintB", caps=(False, True))
    for i in range(4):
        a = math.pi / 2 * i + math.pi / 4
        c, s_ = math.cos(a), math.sin(a)
        tube(k, (c * .82, s_ * .82, .3), (c * .55, s_ * .55, .85), .022, "PPaintA", segs=4)
        tube(k, (c * .55, s_ * .55, .85), (c * .06, s_ * .06, .85), .022, "PPaintA", segs=4)


def tile(k):
    """Rubber safety surface, 1 x 1 m (scale to the play area), 3 cm thick."""
    k.box(-.5, .5, -.5, .5, 0, .03, "PRubber", skip="z-")


def sandpit(k):
    """Sandpit 1 x 1 m unit (scale it; the timber kerb scales with it): sand 5 cm, kerb 25 cm high."""
    t = .08
    k.quad((-.5 + t, -.5 + t, .05), (.5 - t, -.5 + t, .05), (.5 - t, .5 - t, .05), (-.5 + t, .5 - t, .05), "PSand", (0, 0, 1))
    for x0, x1, y0, y1 in ((-.5, .5, -.5, -.5 + t), (-.5, .5, .5 - t, .5), (-.5, -.5 + t, -.5 + t, .5 - t), (.5 - t, .5, -.5 + t, .5 - t)):
        k.box(x0, x1, y0, y1, 0, .25, "PWood", skip="z-")


PICKET_ROLES = ["PPaintA", "PPaintB", "PPaintC", "PPaintD"]


def fence(k):
    """Low playground fence, 2 m (x -1..1), 0.9 m high: one post at x = -1 (the next segment brings the other), two rails,
    eight flat pickets in four colours. Two-sided flat faces: <= 60 triangles."""
    bar(k, -1.04, -.96, -.04, .04, 0, .95, "PPaintC", skip="z-")
    for z0 in (.15, .7):
        k.box(-1, 1, -.02, .02, z0, z0 + .05, "PPaintC", skip="z-x-x+")
    for i in range(8):
        x = -.875 + i * .25
        dquad(k, (x - .055, .025, .05), (x + .055, .025, .05), (x + .055, .025, .85), (x - .055, .025, .85), PICKET_ROLES[i % 4], (0, 1, 0))


def fence_post(k):
    """End post to close the last fence segment."""
    bar(k, -.04, .04, -.04, .04, 0, .95, "PPaintC", skip="z-")


def fence_gate(k):
    """Gate in the low fence, 1.2 m wide (x -0.6..0.6), posts both sides, a frame leaf with four pickets."""
    for x in (-.6, .6):
        bar(k, x - .05, x + .05, -.05, .05, 0, 1.1, "PPaintC", skip="z-")
        k.box(x - .06, x + .06, -.06, .06, 1.1, 1.16, "PPaintB", skip="z-")
    for z0 in (.12, .78):
        k.box(-.55, .55, -.02, .02, z0, z0 + .05, "PPaintB", skip="z-x-x+")
    for i in range(4):
        x = -.39 + i * .26
        dquad(k, (x - .05, .025, .08), (x + .05, .025, .08), (x + .05, .025, .88), (x - .05, .025, .88), PICKET_ROLES[(i + 1) % 4], (0, 1, 0))


# ---------- furniture ----------
def bench(k):
    """Park bench 1.8 m: two concrete side legs, three seat slats, two back slats; faces +y."""
    for x in (-.75, .75):
        k.box(x - .06, x + .06, -.25, .2, 0, .42, "PConcrete", skip="z-")
        k.box(x - .05, x + .05, -.3, -.2, .42, .85, "PConcrete", skip="")
    for i in range(3):
        y = .15 - i * .14
        k.box(-.9, .9, y - .055, y + .055, .42, .46, "PWood", skip="")
    for z in (.55, .72):
        k.box(-.9, .9, -.27, -.23, z, z + .11, "PWood", skip="")


def bin_(k):
    """Litter bin on a post (çöp kovası)."""
    k.prism((0, -.1, 0), "z", .04, .95, 6, "PSteel", caps=(False, True))
    k.prism((0, .12, .35), "z", .2, .5, 8, "PPaintD", caps=(True, False), phase=math.pi / 8)
    k.prism((0, .12, .82), "z", .2, .03, 8, "PDark", caps=(False, True), phase=math.pi / 8)


def lamp(k):
    """Low park lamp: 3.4 m post, lantern with glass, cap."""
    k.prism((0, 0, 0), "z", .1, .5, 8, "PDark", caps=(False, True), phase=math.pi / 8)
    k.prism((0, 0, .5), "z", .045, 2.6, 6, "PDark", caps=(False, False))
    k.prism((0, 0, 3.1), "z", .17, .38, 6, "PLamp", caps=(True, False))
    k.prism((0, 0, 3.0), "z", .1, .1, 6, "PDark", caps=(True, False))
    k.prism((0, 0, 3.48), "z", .24, .05, 6, "PDark", caps=(True, False))
    k.face([(math.cos(a) * .24, math.sin(a) * .24, 3.53) for a in [i * math.pi / 3 for i in range(6)]] , "PDark", (0, 0, 1))


# ---------- outdoor fitness (açık hava spor aleti) ----------
def fit_walker(k):
    """Air walker: central post, top beam (x), two pendulum legs with foot plates, hand bar. Yellow / blue."""
    bar(k, -.07, .07, -.07, .07, 0, 1.7, "PPaintB", skip="z-")
    tube(k, (-.45, 0, 1.6), (.45, 0, 1.6), .045, "PPaintC", caps=(True, True))
    for x, sw in ((-.38, .25), (.38, -.25)):
        tube(k, (x, 0, 1.6), (x, sw, .35), .03, "PPaintC", segs=4)
        bar(k, x - .12, x + .12, sw - .15, sw + .15, .3, .35, "PDark", skip="")
    tube(k, (-.3, -.25, 1.25), (.3, -.25, 1.25), .025, "PPaintB", segs=4)
    tube(k, (0, -.07, 1.25), (0, -.25, 1.25), .025, "PPaintB", segs=4)


def fit_bars(k):
    """Chin-up bar and parallel dip bars."""
    for x in (-.9, .0):
        bar(k, x - .05, x + .05, -.05, .05, 0, 2.2, "PPaintB", skip="z-")
    tube(k, (-.95, 0, 2.15), (.05, 0, 2.15), .025, "PPaintC", segs=6, caps=(True, True))
    for y in (-.28, .28):
        bar(k, .45, .55, y - .04, y + .04, 0, 1.2, "PPaintB", skip="z-")
        bar(k, 1.35, 1.45, y - .04, y + .04, 0, 1.2, "PPaintB", skip="z-")
        tube(k, (.4, y, 1.2), (1.5, y, 1.2), .025, "PPaintC", segs=6, caps=(True, True))


# ---------- sports ----------
def goal(k):
    """Five-a-side goal 3 x 2 m, white posts, net 1 m deep (PNet, two-sided)."""
    r = .05
    for x in (-1.5, 1.5):
        tube(k, (x, 0, 0), (x, 0, 2.0), r, "PWhite", caps=(False, True))
        tube(k, (x, 0, 2.0), (x, -1.0, 1.6), .025, "PWhite", segs=4)
        tube(k, (x, -1.0, 1.6), (x, -1.0, 0), .025, "PWhite", segs=4)
    tube(k, (-1.55, 0, 2.0), (1.55, 0, 2.0), r, "PWhite", caps=(True, True))
    tube(k, (-1.5, -1.0, 0.02), (1.5, -1.0, 0.02), .025, "PWhite", segs=4)
    dquad(k, (-1.5, -1.0, 0), (1.5, -1.0, 0), (1.5, -1.0, 1.6), (-1.5, -1.0, 1.6), "PNet", (0, -1, 0))
    dquad(k, (-1.5, 0, 2.0), (1.5, 0, 2.0), (1.5, -1.0, 1.6), (-1.5, -1.0, 1.6), "PNet", (0, -.4, 1))
    for x in (-1.5, 1.5):
        k.face([(x, 0, 0), (x, -1.0, 0), (x, -1.0, 1.6), (x, 0, 2.0)], "PNet", (1, 0, 0))
        k.face([(x, 0, 0), (x, -1.0, 0), (x, -1.0, 1.6), (x, 0, 2.0)], "PNet", (-1, 0, 0))


def hoop(k):
    """Basketball hoop: pole 1.2 m behind the board, arm, 1.8 x 1.05 board (bottom 2.9), rim at 3.05 m facing +y."""
    k.prism((0, -1.2, 0), "z", .08, 3.6, 8, "PPaintC", caps=(False, True))
    tube(k, (0, -1.2, 3.3), (0, -.05, 3.3), .05, "PPaintC")
    tube(k, (0, -1.2, 2.7), (0, -.05, 3.1), .04, "PPaintC")
    k.box(-.9, .9, -.05, 0, 2.9, 3.95, "PWhite", skip="")
    k.rect_y(-.3, .3, 2.95, 3.4, .002, "PPaintA")
    k.rect_y(-.27, .27, 2.98, 3.37, .003, "PWhite")
    n, rr = 8, .23
    cy = .38
    pts = [(math.cos(2 * math.pi * i / n) * rr, cy + math.sin(2 * math.pi * i / n) * rr) for i in range(n)]
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        tube(k, (a[0], a[1], 3.05), (b[0], b[1], 3.05), .012, "PPaintA", segs=3)
    bar(k, -.06, .06, 0, cy - rr, 3.03, 3.06, "PPaintA", skip="")
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        q = [(a[0], a[1], 3.05), (b[0], b[1], 3.05), (b[0] * .6, cy + (b[1] - cy) * .6, 2.65), (a[0] * .6, cy + (a[1] - cy) * .6, 2.65)]
        m = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2 - cy)
        k.quad(*q, "PNet", (m[0], m[1], 0)); k.quad(*q, "PNet", (-m[0], -m[1], 0))


def wire_fence(k):
    """Sports court wire fence, 3 m long (x -1.5..1.5), 3 m high: one post at x = -1.5, top and bottom rail, mesh panel
    (PNet, two-sided, UV in metres for a tiling diamond-mesh cut-out texture)."""
    k.prism((-1.5, 0, 0), "z", .04, 3.05, 6, "PSteel", caps=(False, True))
    for z in (.1, 2.95):
        tube(k, (-1.5, 0, z), (1.5, 0, z), .025, "PSteel", segs=4)
    dquad(k, (-1.5, 0, .05), (1.5, 0, .05), (1.5, 0, 3.0), (-1.5, 0, 3.0), "PNet", (0, 1, 0))


def wire_gate(k):
    """Gate in the wire fence: 1.2 m opening (x -0.6..0.6), 3 m posts both sides, a 2.1 m framed mesh leaf."""
    for x in (-.65, .65):
        k.prism((x, 0, 0), "z", .045, 3.05, 6, "PSteel", caps=(False, True))
    for z in (.08, 2.15):
        tube(k, (-.58, 0, z), (.58, 0, z), .02, "PSteel", segs=4)
    for x in (-.58, .58):
        tube(k, (x, 0, .08), (x, 0, 2.15), .02, "PSteel", segs=4)
    tube(k, (-.65, 0, 2.95), (.65, 0, 2.95), .025, "PSteel", segs=4)
    dquad(k, (-.58, 0, .08), (.58, 0, .08), (.58, 0, 2.15), (-.58, 0, 2.15), "PNet", (0, 1, 0))
    dquad(k, (-.65, 0, 2.2), (.65, 0, 2.2), (.65, 0, 2.95), (-.65, 0, 2.95), "PNet", (0, 1, 0))


def wire_post(k):
    k.prism((0, 0, 0), "z", .04, 3.05, 6, "PSteel", caps=(False, True))


def line(k):
    """Court line, 1 x 1 m unit (scale x to the length, y to the width, e.g. 0.08 m), 6 mm above the court."""
    k.quad((-.5, -.5, .006), (.5, -.5, .006), (.5, .5, .006), (-.5, .5, .006), "PLine", (0, 0, 1))


def court(k):
    """Court surface 1 x 1 m unit (scale), 2 cm; role PCourt (artificial turf green, tartan red or acrylic blue/green
    from the palette)."""
    k.box(-.5, .5, -.5, .5, 0, .02, "PCourt", skip="z-")


part("Park_PlayTower", play_tower)
part("Park_Swing", swing)
part("Park_Seesaw", seesaw)
part("Park_SpringRider", spring_rider)
part("Park_Roundabout", roundabout)
part("Park_Tile", tile)
part("Park_Sandpit", sandpit)
part("Park_Fence", fence)
part("Park_FencePost", fence_post)
part("Park_FenceGate", fence_gate)
part("Park_Bench", bench)
part("Park_Bin", bin_)
part("Park_Lamp", lamp)
part("Park_FitWalker", fit_walker)
part("Park_FitBars", fit_bars)
part("Park_Goal", goal)
part("Park_Hoop", hoop)
part("Park_WireFence", wire_fence)
part("Park_WireGate", wire_gate)
part("Park_WirePost", wire_post)
part("Park_Line", line)
part("Park_Court", court)

for n, t in parts:
    print(f"[make_park_kit] {n}: {t} tris")
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_park_kit] exported", OUT)
