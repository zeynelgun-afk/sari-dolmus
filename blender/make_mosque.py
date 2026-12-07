"""
Modular parts of a Turkish neighbourhood mosque (Ottoman revival, reinforced concrete): Unity builds every real
mosque of the map from them on its OpenStreetMap footprint. Output: Resources/Models/Mosque.fbx, one mesh object per
part, all at the origin. The assembly rule (which part where, at what scale) is blender/mosque_layout.py; the parts are
built to the numbers at its top. docs/CAMI_MODELI.md is the description for the Unity side.

Part frame (Blender, the same as BuildingKit): x along the wall, +y out of the wall (Unity +z), z up; origin at the
bottom centre on the footprint line unless the part says otherwise. Unit parts (scaled in Unity):
    Mosque_Hall       1 x 1 x 1 box (walls + flat roof), origin bottom centre; also the annex blocks and far portico
    Mosque_Cornice    1 m of wall top (scaled along x), origin on the wall line at the wall top
    Mosque_Plinth     1 m of stone base band (scaled along x)
    Mosque_Dome       drum + lead dome, radius 1 (uniform scale = radius), origin at the roof, centre
    Mosque_HalfDome   half dome radius 1, origin at the middle of its diameter, bulging towards +y
    Mosque_Turret     corner weight turret, radius 1
    Mosque_SmallDome  portico bay dome, radius 1
    Mosque_Portico    one arcade bay 4 (x) x 5 (y) x 6 (z, ceiling; roof top 6.35), origin on the wall line behind it
    Mosque_PorticoEnd side arch closing the arcade, in the plane x = 0, same y/z units as the bay
    Mosque_Column     column of the arcade (height scaled with the bay), origin at its foot
Fixed-size parts: Mosque_WallBay (two window tiers, 3.4 m), Mosque_WallBayLow (one tier), Mosque_Oculus (origin at its
centre), Mosque_Door, Mosque_Minaret (one balcony, 35.9 m), Mosque_Minaret2 (two balconies, 47.45 m), Mosque_Sadirvan
(ablution fountain, origin centre), Mosque_Alem (crescent finial; its open side faces +y = towards the qibla when
placed on a dome). Far (LazyCells band 2) stand-ins: Mosque_Dome_Far, Mosque_HalfDome_Far, Mosque_Minaret_Far,
Mosque_Minaret2_Far.

Material names are roles (Unity swaps in its own materials):
    MWall (plaster / stone body)  MTrim (cut-stone trims)  MAccent (tile tympana, inscription)  MLead (lead domes, cones)
    MRoof (flat roofs)  KPane (window glass, the building kit's role: per-window night lights work unchanged)
    MWood (doors)  MGold (alem)  MMarble (floors, columns, fountain)  MIron (window bars)

    blender -b --factory-startup --python-exit-code 1 --python blender/make_mosque.py -- [--out <fbx>] [--blend <blend>]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import mosque_layout as ML  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/Mosque.fbx")))
BLEND = sd.arg("--blend")

sd.reset()
R = {
    "MWall": sd.mat("MWall", 0xEDE4D3, .9), "MTrim": sd.mat("MTrim", 0xCDBE9C, .8), "MAccent": sd.mat("MAccent", 0x2E7A86, .5),
    "MLead": sd.mat("MLead", 0x8C979F, .45, .55), "MRoof": sd.mat("MRoof", 0xA9A59D, .95), "KPane": sd.mat("KPane", 0x3D5566, .05, .6),
    "MWood": sd.mat("MWood", 0x5B3A22, .6), "MGold": sd.mat("MGold", 0xD8B13C, .25, 1.0), "MMarble": sd.mat("MMarble", 0xF1EEE7, .3),
    "MIron": sd.mat("MIron", 0x2A2C2F, .5, .6),
}
TAU = 2 * math.pi


class MB(sd.KitMesh):
    """KitMesh plus smooth faces (vertices shared within a smooth group, so the FBX normals are averaged), merging of
    a sub-mesh under a matrix, and surfaces of revolution."""

    def __init__(self, roles, uv_m=3.6):
        super().__init__(roles, uv_m)
        self.smooth = []
        self.shared = {}

    def face(self, pts, role, n=None, smooth=None):
        pts = [Vector(p) for p in pts]
        if n is not None:
            nn = Vector((0, 0, 0))
            for i in range(len(pts)):
                a, b = pts[i], pts[(i + 1) % len(pts)]
                nn += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
            if nn.dot(Vector(n)) < 0:
                pts.reverse()
        idx = []
        for p in pts:
            if smooth is not None:
                key = (smooth, round(p.x, 4), round(p.y, 4), round(p.z, 4))
                if key not in self.shared:
                    self.shared[key] = len(self.v)
                    self.v.append(p)
                idx.append(self.shared[key])
            else:
                idx.append(len(self.v))
                self.v.append(p)
        if len(set(idx)) < 3:
            return
        self.f.append(tuple(idx))
        self.fm.append(self._mi(role))
        self.smooth.append(smooth is not None)

    def merge(self, other, m):
        """Append another MB's faces transformed by matrix m (rotation + uniform scale + translation)."""
        for f, mi, sm in zip(other.f, other.fm, other.smooth):
            role = other.used[mi]
            pts = [m @ other.v[i] for i in f]
            self.face(pts, role, None, ("m%d" % id(other)) if sm else None)

    def revolve(self, prof, segs, role, c=(0, 0, 0), phase=0.0, smooth=None, a0=0.0, a1=TAU):
        """Surface of revolution about the vertical through c; prof = [(r, z)...] from bottom to top along the outside
        (so (dz, -dr) is the outward normal); a0..a1: the swept angle (a part of a circle for half domes)."""
        c = Vector(c)
        full = abs(a1 - a0 - TAU) < 1e-6
        n = segs
        ang = [a0 + (a1 - a0) * i / n for i in range(n + 1)]
        if full:
            ang = [phase + a for a in ang]
        for j in range(len(prof) - 1):
            (r0, z0), (r1, z1) = prof[j], prof[j + 1]
            nr, nz = z1 - z0, -(r1 - r0)
            for i in range(n):
                t0, t1 = ang[i], ang[i + 1]
                tm = (t0 + t1) / 2
                p = lambda r, t, z: (c.x + r * math.cos(t), c.y + r * math.sin(t), c.z + z)
                q = [p(r0, t0, z0), p(r0, t1, z0), p(r1, t1, z1), p(r1, t0, z1)]
                hint = (nr * math.cos(tm), nr * math.sin(tm), nz)
                if r1 < 1e-6:
                    q = q[:3]
                elif r0 < 1e-6:
                    q = [q[0], q[2], q[3]]
                self.face(q, role, hint, smooth)

    def build(self, name):
        o = super().build(name)
        for poly, sm in zip(o.data.polygons, self.smooth):
            poly.use_smooth = sm
        return o


parts = []


def part(name, fn):
    k = MB(R)
    fn(k)
    o = k.build(name)
    parts.append((name, k.tris()))
    return o


# ---------- arch and window helpers (wall frame: x along, y out, z up) ----------
def arch(xl, xr, zs, rr, segs):
    """Two-centred pointed arch from the left springing (xl, zs) to the right one; rr = radius of each arc (rr = half
    the span gives a round arch). Returns the points left -> apex -> right."""
    w = xr - xl
    rr = max(rr, w / 2)
    cl, cr = xl + rr, xr - rr
    amax = math.acos(max(-1, min(1, (w / 2 - rr) / rr)))      # angle of the apex seen from the left centre
    left = [(cl + rr * math.cos(t), zs + rr * math.sin(t)) for t in [math.pi - (math.pi - amax) * i / segs for i in range(segs + 1)]]
    right = [(2 * ((xl + xr) / 2) - x, z) for x, z in reversed(left[:-1])]
    return left + right


def opening(xl, xr, zb, zs, rr, segs):
    """Open outline left jamb foot -> up -> arch -> right jamb foot (rr None: flat head at zs)."""
    if rr is None:
        top = [(xl, zs), (xr, zs)]
    else:
        top = arch(xl, xr, zs, rr, segs)
    if zs - zb < 1e-6:
        return top
    return [(xl, zb)] + top + [(xr, zb)]


def framed(k, xl, xr, zb, zs, rr, w, d, g, fill, segs=4, sill=True, reveal_role="MTrim", frame_role="MTrim", y0=0.0):
    """Opening with a cut-stone surround of width w standing d out of the wall (wall face at y0), the fill (glass,
    tile, door) at y0 + g. Faces: surround front, its outer edge, the reveal, the fill, a sill."""
    inner = opening(xl, xr, zb, zs, rr, segs)
    outer = opening(xl - w, xr + w, zb, zs, None if rr is None else rr + w, segs)
    if rr is None:
        outer = [(xl - w, zb), (xl - w, zs + w), (xr + w, zs + w), (xr + w, zb)]
        inner = [(xl, zb), (xl, zs), (xr, zs), (xr, zb)]
    yd, yg = y0 + d, y0 + g
    cxm, czm = (xl + xr) / 2, (zb + zs) / 2
    for i in range(len(inner) - 1):
        (ax, az), (bx, bz) = inner[i], inner[i + 1]
        (ox, oz), (px, pz) = outer[i], outer[i + 1]
        k.face([(ax, yd, az), (bx, yd, bz), (px, yd, pz), (ox, yd, oz)], frame_role, (0, 1, 0))
        # outer edge of the surround (wall to its face)
        ex, ez = (ox + px) / 2 - cxm, (oz + pz) / 2 - czm
        k.face([(ox, y0, oz), (px, y0, pz), (px, yd, pz), (ox, yd, oz)], frame_role, (ex, 0, ez))
        # reveal, facing the middle of the opening
        mx, mz = (ax + bx) / 2, (az + bz) / 2
        k.face([(ax, yg, az), (bx, yg, bz), (bx, yd, bz), (ax, yd, az)], reveal_role, (cxm - mx, 0, (zb + zs) / 2 - mz))
    if fill:
        k.face([(x, yg, z) for x, z in inner], fill, (0, 1, 0))
    if sill:
        k.box(xl - w - .04, xr + w + .04, y0, yd + .06, zb - .12, zb, "MTrim", skip="y-")


# lower window: rectangular, iron bars, a tile tympanum under a pointed relieving arch; upper: pointed arch window
LW = (-.62, .62, 1.05, 3.0)
UW = (-.5, .5, 4.75, 6.15)


def lower_tier(k):
    xl, xr, zb, zt = LW
    framed(k, xl, xr, zb, zt, None, .15, .12, .02, "KPane")
    for x in (-.31, 0, .31):                                                   # bars: front faces only
        k.rect_y(x - .016, x + .016, zb, zt, .06, "MIron")
    k.rect_y(xl, xr, 2.0 - .016, 2.0 + .016, .062, "MIron")
    framed(k, xl, xr, zt + .15, zt + .15, .62 * (xr - xl), .13, .10, .03, "MAccent", segs=3, sill=False)


def upper_tier(k):
    xl, xr, zb, zs = UW
    framed(k, xl, xr, zb, zs, .62 * (xr - xl), .14, .12, .02, "KPane", segs=3)


def wall_bay(k):
    lower_tier(k)
    upper_tier(k)


def oculus(k):
    """Round window, origin at its centre (Unity puts it OCULUS_DROP under the wall top)."""
    n, r, w, d = 12, .55, .14, .12
    ring_i = [(r * math.cos(TAU * i / n), r * math.sin(TAU * i / n)) for i in range(n + 1)]
    ring_o = [((r + w) * math.cos(TAU * i / n), (r + w) * math.sin(TAU * i / n)) for i in range(n + 1)]
    for i in range(n):
        (ax, az), (bx, bz) = ring_i[i], ring_i[i + 1]
        (ox, oz), (px, pz) = ring_o[i], ring_o[i + 1]
        k.face([(ax, d, az), (bx, d, bz), (px, d, pz), (ox, d, oz)], "MTrim", (0, 1, 0))
        k.face([(ox, 0, oz), (px, 0, pz), (px, d, pz), (ox, d, oz)], "MTrim", ((ox + px), 0, (oz + pz)))
        k.face([(ax, .02, az), (bx, .02, bz), (bx, d, bz), (ax, d, az)], "MTrim", (-(ax + bx), 0, -(az + bz)))
    k.face([(x, .02, z) for x, z in ring_i[:-1]], "KPane", (0, 1, 0))


def hall(k):
    k.box(-.5, .5, -.5, .5, 0, 1, "MWall", skip="z-z+")
    k.quad((-.5, -.5, 1), (.5, -.5, 1), (.5, .5, 1), (-.5, .5, 1), "MRoof", (0, 0, 1))


def cornice(k):
    """Wall top, 1 m: two-step projecting moulding under the roof line, parapet 0.55 above the roof with a cap."""
    k.box(-.5, .5, 0, .16, -.62, -.40, "MTrim", skip="y-x-x+")
    k.box(-.5, .5, 0, .32, -.40, -.18, "MTrim", skip="y-x-x+")
    k.box(-.5, .5, 0, .2, -.18, 0, "MWall", skip="y-x-x+z+")
    k.rect_y(-.5, .5, 0, .55, .2, "MWall")
    k.rect_y(-.5, .5, 0, .55, -.05, "MWall", back=True)
    k.box(-.5, .5, -.1, .26, .55, .64, "MTrim", skip="z-x-x+")


def plinth(k):
    k.box(-.5, .5, 0, .07, 0, .75, "MTrim", skip="y-z-x-x+")


def door(k):
    """Main portal: pointed-arch stone surround, wooden double door, tile tympanum, inscription plate, marble steps."""
    xl, xr, zs = -.95, .95, 2.9
    rr = .62 * (xr - xl)
    framed(k, xl, xr, 0, zs, rr, .32, .22, .03, None, segs=5, sill=False)
    k.rect_y(xl, xr, 0, zs, .04, "MWood")
    k.box(-.02, .02, .04, .07, 0, zs, "MIron", skip="y-z-z+")                 # meeting stile
    for s in (-1, 1):                                                           # raised panels
        for z0, z1 in ((.3, 1.3), (1.55, 2.65)):
            k.box(s * .5 - .3, s * .5 + .3, .04, .07, z0, z1, "MWood", skip="y-")
    k.box(xl, xr, .03, .12, zs, zs + .1, "MTrim", skip="y-")                   # lintel
    tymp = arch(xl, xr, zs + .1, rr, 5)
    k.face([(x, .035, z) for x, z in tymp], "MAccent", (0, 1, 0))
    top = zs + .1 + math.sqrt(rr * rr - (rr - (xr - xl) / 2) ** 2) + .32
    k.box(-.9, .9, 0, .1, top + .08, top + .42, "MAccent", skip="y-")           # kitabe (inscription plate)
    k.box(-.94, .94, 0, .12, top + .03, top + .08, "MTrim", skip="y-")
    k.box(-1.6, 1.6, 0, 1.0, 0, .16, "MMarble", skip="y-z-")
    k.box(-1.6, 1.6, 1.0, 1.4, 0, .08, "MMarble", skip="y-z-")


# ---------- domes ----------
def dome_prof(r, z0, h, rings):
    return [(r * math.cos(.5 * math.pi * i / rings), z0 + h * math.sin(.5 * math.pi * i / rings)) for i in range(rings + 1)]


def dome(k):
    """Unit radius: octagonal base 0..0.12, drum (16 sides, 16 arched windows, pilasters) to 0.50, cornice to 0.56,
    lead dome to 1.56, finial stub to DOME_TOP (1.58)."""
    k.prism((0, 0, 0), "z", 1.12, .12, 8, "MTrim", caps=(False, True), phase=math.pi / 8)
    n = 16
    k.prism((0, 0, .12), "z", 1.0, .38, n, "MWall", caps=(False, False))
    ap = 1.0 * math.cos(math.pi / n)                                            # facet apothem
    for i in range(n):
        a = TAU * (i + .5) / n
        w = MB(R)
        framed(w, -.075, .075, .17, .36, .62 * .15, .025, .02, .004, "KPane", segs=2, sill=False)
        m = Matrix.Translation((ap * math.cos(a), ap * math.sin(a), 0)) @ Matrix.Rotation(a - math.pi / 2, 4, "Z")
        k.merge(w, m)
        # pilaster on the facet edge
        b = TAU * i / n
        e = MB(R)
        e.box(-.025, .025, -.01, .035, .12, .5, "MTrim", skip="y-z-z+")
        k.merge(e, Matrix.Translation((1.0 * math.cos(b), 1.0 * math.sin(b), 0)) @ Matrix.Rotation(b - math.pi / 2, 4, "Z"))
    k.revolve([(1.0, .5), (1.06, .52), (1.06, .56), (.97, .56)], n, "MTrim")
    k.revolve(dome_prof(.97, .56, 1.0, 8), 24, "MLead", smooth="dome")
    k.prism((0, 0, 1.555), "z", .05, .025, 6, "MLead", caps=(False, True))


def dome_far(k):
    k.prism((0, 0, 0), "z", 1.12, .12, 8, "MTrim", caps=(False, True), phase=math.pi / 8)
    k.prism((0, 0, .12), "z", 1.0, .44, 12, "MWall", caps=(False, False))
    k.revolve(dome_prof(.99, .56, 1.0, 3), 12, "MLead", smooth="d")


def half_dome(k, far=False):
    """Unit radius half dome: low half drum (0..0.30) with small windows, cornice, a quarter sphere to 1.30 bulging
    towards +y, and a half barrel back to y = -0.8 (it disappears inside the main dome's drum)."""
    segs = 6 if far else 12
    a0, a1 = 0.0, math.pi
    k.revolve([(1.0, 0), (1.0, .30)], segs // 2 if far else 8, "MWall", a0=a0, a1=a1)
    if not far:
        for i in range(3):
            a = math.pi * (i + 1) / 4
            w = MB(R)
            framed(w, -.07, .07, .07, .2, .62 * .14, .02, .02, .004, "KPane", segs=3, sill=False)
            k.merge(w, Matrix.Translation((math.cos(a), math.sin(a), 0)) @ Matrix.Rotation(a - math.pi / 2, 4, "Z"))
        k.revolve([(1.0, .30), (1.05, .32), (1.05, .35), (.96, .35)], 8, "MTrim", a0=a0, a1=a1)
    prof = dome_prof(.96, .35, .95, 2 if far else 6)
    k.revolve(prof, segs, "MLead", smooth=None if far else "hd", a0=a0, a1=a1)
    # half barrel and its walls back into the main drum
    for i in range(segs):
        t0, t1 = math.pi * i / segs, math.pi * (i + 1) / segs
        p = lambda t, y: (.96 * math.cos(t), y, .35 + .95 * math.sin(t))
        k.face([p(t0, 0), p(t1, 0), p(t1, -.8), p(t0, -.8)], "MLead", (math.cos((t0 + t1) / 2), 0, math.sin((t0 + t1) / 2)))
    for s in (-1, 1):
        k.quad((s * 1.0, -.8, 0), (s * 1.0, 0, 0), (s * 1.0, 0, .35), (s * 1.0, -.8, .35), "MWall", (s, 0, 0))
        k.quad((s * .96, -.8, .35), (s * 1.0, -.8, .35), (s * 1.0, 0, .35), (s * .96, 0, .35), "MTrim", (0, 0, 1))


def turret(k):
    """Weight turret on a hall corner, unit radius: octagonal shaft with window slits, cornice, small dome, finial."""
    k.prism((0, 0, 0), "z", 1.0, 1.55, 8, "MWall", caps=(False, False), phase=math.pi / 8)
    ap = math.cos(math.pi / 8)
    for i in range(0, 8, 2):
        a = TAU * i / 8
        w = MB(R)
        w.face([(x, .01, z) for x, z in opening(-.12, .12, .6, 1.05, .62 * .24, 2)], "KPane", (0, 1, 0))
        k.merge(w, Matrix.Translation((ap * math.cos(a), ap * math.sin(a), 0)) @ Matrix.Rotation(a - math.pi / 2, 4, "Z"))
    k.revolve([(1.0, 1.55), (1.12, 1.6), (1.12, 1.7), (.95, 1.7)], 8, "MTrim", phase=math.pi / 8)
    k.revolve(dome_prof(.95, 1.7, .95, 4), 12, "MLead", smooth="t")
    k.prism((0, 0, 2.64), "z", .07, .26, 6, "MGold", caps=(False, True))


def small_dome(k):
    """Portico bay dome, unit radius: low octagonal drum, cornice, dome to SMALL_TOP, finial."""
    k.prism((0, 0, 0), "z", 1.05, .16, 8, "MWall", caps=(False, False), phase=math.pi / 8)
    k.revolve([(1.05, .16), (1.1, .18), (1.1, .22), (1.0, .22)], 8, "MTrim", phase=math.pi / 8)
    k.revolve(dome_prof(1.0, .22, .93, 4), 12, "MLead", smooth="s")
    k.prism((0, 0, 1.14), "z", .05, .11, 6, "MGold", caps=(False, True))


# ---------- portico ----------
P_SPR, P_CEIL, P_TOP = 3.5, ML.PORTICO_H, ML.PORTICO_TOP
P_FY0, P_FY1 = 4.4, 5.0                         # front arch wall, between its back and front faces


def spandrel(k, x0, x1, xl, xr, zs, zt, rr, y, n, segs, along="x", c=0.0):
    """Wall with a pointed arch opening between xl and xr (springing zs) filling x0..x1 x zs..zt, at depth y facing n.
    along = 'y' puts the same thing in the y-z plane at x = c (the end arches)."""
    pts = arch(xl, xr, zs, rr, segs)
    P = (lambda u, z: (u, y, z)) if along == "x" else (lambda u, z: (c, u, z))
    for i in range(len(pts) - 1):
        (ax, az), (bx, bz) = pts[i], pts[i + 1]
        k.face([P(ax, az), P(bx, bz), P(bx, zt), P(ax, zt)], "MWall", n)
    k.face([P(x0, zs), P(xl, zs), P(xl, zt), P(x0, zt)], "MWall", n)
    k.face([P(xr, zs), P(x1, zs), P(x1, zt), P(xr, zt)], "MWall", n)


def soffit(k, xl, xr, zs, rr, ya, yb, segs):
    pts = arch(xl, xr, zs, rr, segs)
    mxc = (xl + xr) / 2
    for i in range(len(pts) - 1):
        (ax, az), (bx, bz) = pts[i], pts[i + 1]
        mx, mz = (ax + bx) / 2, (az + bz) / 2
        k.face([(ax, ya, az), (bx, ya, bz), (bx, yb, bz), (ax, yb, az)], "MTrim", (mxc - mx, 0, zs - mz))


def arch_band(k, xl, xr, zs, rr, w, y, d, segs, role="MTrim"):
    """Cut-stone band (voussoirs) of width w around a pointed arch, standing d in front of the wall face at y."""
    inner, outer = arch(xl, xr, zs, rr, segs), arch(xl - w, xr + w, zs, rr + w, segs)
    cx = (xl + xr) / 2
    for i in range(len(inner) - 1):
        (ax, az), (bx, bz) = inner[i], inner[i + 1]
        (ox, oz), (px, pz) = outer[i], outer[i + 1]
        k.face([(ax, y + d, az), (bx, y + d, bz), (px, y + d, pz), (ox, y + d, oz)], role, (0, 1, 0))
        k.face([(ox, y, oz), (px, y, pz), (px, y + d, pz), (ox, y + d, oz)], role, ((ox + px) / 2 - cx, 0, (oz + pz) / 2 - zs))
        k.face([(ax, y, az), (bx, y, bz), (bx, y + d, bz), (ax, y + d, az)], role, (cx - (ax + bx) / 2, 0, zs - (az + bz) / 2))


def portico(k):
    """One arcade bay of the son cemaat yeri, 4 m wide, 5 m deep: marble floor and step, pointed front arch between
    two column axes (x = +-2, columns are separate), ceiling, roof slab (top 6.35) with a stone fascia."""
    xl, xr = -1.72, 1.72
    rr = .62 * (xr - xl)
    spandrel(k, -2, 2, xl, xr, P_SPR, P_CEIL, rr, P_FY1, (0, 1, 0), 6)
    spandrel(k, -2, 2, xl, xr, P_SPR, P_CEIL, rr, P_FY0, (0, -1, 0), 6)
    soffit(k, xl, xr, P_SPR, rr, P_FY0, P_FY1, 6)
    arch_band(k, xl, xr, P_SPR, rr, .3, P_FY1, .05, 6)
    k.box(-2, 2, P_FY1, P_FY1 + .06, P_CEIL - .35, P_CEIL - .2, "MTrim", skip="y-x-x+")   # string course under the fascia
    k.quad((-2, 0, P_CEIL), (2, 0, P_CEIL), (2, P_FY0, P_CEIL), (-2, P_FY0, P_CEIL), "MWall", (0, 0, -1))
    k.quad((-2, P_FY1, P_CEIL), (2, P_FY1, P_CEIL), (2, 5.15, P_CEIL), (-2, 5.15, P_CEIL), "MTrim", (0, 0, -1))
    k.rect_y(-2, 2, P_CEIL, P_TOP, 5.15, "MTrim")
    k.quad((-2, 0, P_TOP), (2, 0, P_TOP), (2, 5.15, P_TOP), (-2, 5.15, P_TOP), "MRoof", (0, 0, 1))
    k.box(-2, 2, 0, P_FY1, 0, .35, "MMarble", skip="y-z-x-x+")
    k.box(-2, 2, P_FY1, P_FY1 + .4, 0, .17, "MMarble", skip="y-z-x-x+")


def portico_end(k):
    """Side arch of the arcade in the plane x = 0 (faces both ways), from the wall (y = 0) to the front column."""
    yl, yr = .45, 4.45
    rr = .55 * (yr - yl)
    # closes the ends of the floor and the roof slab of the bays
    k.box(-.3, .3, 0, P_FY1 + .4, 0, .35, "MMarble", skip="z-y-")
    k.box(-.3, .3, 0, 5.15, P_CEIL, P_TOP, "MTrim", skip="z-y-")
    for s in (-1, 1):
        x = s * .3
        pts = arch(yl, yr, P_SPR, rr, 6)
        for i in range(len(pts) - 1):
            (ay, az), (by, bz) = pts[i], pts[i + 1]
            k.face([(x, ay, az), (x, by, bz), (x, by, P_CEIL), (x, ay, P_CEIL)], "MWall", (s, 0, 0))
        k.face([(x, 0, .35), (x, yl, .35), (x, yl, P_CEIL), (x, 0, P_CEIL)], "MWall", (s, 0, 0))
        k.face([(x, yr, P_SPR), (x, P_FY1, P_SPR), (x, P_FY1, P_CEIL), (x, yr, P_CEIL)], "MWall", (s, 0, 0))
    pts = arch(yl, yr, P_SPR, rr, 6)
    for i in range(len(pts) - 1):
        (ay, az), (by, bz) = pts[i], pts[i + 1]
        my, mz = (ay + by) / 2, (az + bz) / 2
        k.face([(-.3, ay, az), (-.3, by, bz), (.3, by, bz), (.3, ay, az)], "MTrim", (0, (yl + yr) / 2 - my, P_SPR - mz))
    k.quad((-.3, yl, .35), (.3, yl, .35), (.3, yl, P_SPR), (-.3, yl, P_SPR), "MWall", (0, 1, 0))     # pier face
    k.quad((-.3, P_FY1, P_SPR), (.3, P_FY1, P_SPR), (.3, P_FY1, P_CEIL), (-.3, P_FY1, P_CEIL), "MWall", (0, 1, 0))


def column(k):
    """Marble column of the arcade: plinth block, round shaft, stalactite-like capital as a flared block."""
    k.box(-.3, .3, -.3, .3, 0, .65, "MMarble", skip="z-")
    k.revolve([(.26, .65), (.24, 3.15)], 12, "MMarble", smooth="col")
    k.revolve([(.24, 3.15), (.34, 3.38)], 8, "MTrim", phase=math.pi / 8)
    k.box(-.36, .36, -.36, .36, 3.38, P_SPR, "MTrim", skip="z-")


# ---------- minaret ----------
def alem(k, z0=0.0, s=1.0, crescent_dir=1, crescent=True):
    """Finial: rod, three balls, crescent in the y-z plane opening towards crescent_dir * y."""
    def ball(z, r):
        k.revolve([(0, z - r)] + [(r * math.sin(math.pi * i / 4), z - r * math.cos(math.pi * i / 4)) for i in range(1, 4)] + [(0, z + r)], 8, "MGold", smooth="b%.3f" % z)
    k.prism((0, 0, z0), "z", .045 * s, .3 * s, 6, "MGold", caps=(False, False))
    ball(z0 + .45 * s, .16 * s)
    k.prism((0, 0, z0 + .6 * s), "z", .04 * s, .1 * s, 6, "MGold", caps=(False, False))
    ball(z0 + .8 * s, .12 * s)
    ball(z0 + 1.02 * s, .09 * s)
    if not crescent:
        return
    zc, ro, ri, off, n = z0 + 1.48 * s, .42 * s, .35 * s, .17 * s, 10
    # crescent: outer arc of the full circle minus the inner (offset) circle, as a strip between the two arcs
    # points of the outer circle not inside the inner one, from tip to tip
    tips = []
    th = math.acos(max(-1, min(1, (ro * ro + off * off - ri * ri) / (2 * ro * off))))   # outer angle of the tips
    outer = [(ro * math.cos(t), ro * math.sin(t)) for t in [th + (TAU - 2 * th) * i / n for i in range(n + 1)]]
    # matching inner arc points (on the inner circle, centre (off, 0)), from tip to tip the other way round
    tip_in = math.atan2(outer[0][1], outer[0][0] - off)
    inner = [(off + ri * math.cos(t), ri * math.sin(t)) for t in [tip_in + (TAU - 2 * tip_in) * i / n for i in range(n + 1)]]
    th_ = .025 * s
    Pt = lambda u, v, x: (x, crescent_dir * u, zc + v)
    for i in range(n):
        (a, b), (c_, d) = outer[i], outer[i + 1]
        (e, f), (g, h) = inner[i], inner[i + 1]
        for sx in (-1, 1):
            k.face([Pt(a, b, sx * th_), Pt(c_, d, sx * th_), Pt(g, h, sx * th_), Pt(e, f, sx * th_)], "MGold", (sx, 0, 0))
        k.face([Pt(a, b, -th_), Pt(c_, d, -th_), Pt(c_, d, th_), Pt(a, b, th_)], "MGold", (0, crescent_dir * (a + c_), b + d))
        k.face([Pt(e, f, -th_), Pt(g, h, -th_), Pt(g, h, th_), Pt(e, f, th_)], "MGold", (0, -crescent_dir * (e + g - 2 * off), -(f + h)))


def pedestal(k):
    """Square base (kürsü) 2.9 m to 7.4 m: stone plinth, door on +y, slit windows, cornice."""
    h2 = ML.MINARET_BASE / 2
    k.box(-h2, h2, -h2, h2, 0, 7.1, "MWall", skip="z-z+")
    k.box(-h2 - .06, h2 + .06, -h2 - .06, h2 + .06, 0, .75, "MTrim", skip="z-")
    k.box(-h2 - .1, h2 + .1, -h2 - .1, h2 + .1, 7.1, 7.4, "MTrim", skip="z-")
    w = MB(R)
    framed(w, -.45, .45, .0, 1.9, .62 * .9, .14, .1, .02, "MWood", segs=3, sill=False)
    k.merge(w, Matrix.Translation((0, h2, .75)))
    for a in (0, math.pi / 2, math.pi, 3 * math.pi / 2):
        w = MB(R)
        w.face([(x, .02, z) for x, z in opening(-.13, .13, 4.3, 5.0, .62 * .26, 2)], "KPane", (0, 1, 0))
        k.merge(w, Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((0, h2, 0)))


def balcony(k, z, r_in, r_out, r_floor, segs=12):
    """Şerefe: corbelled underside from the shaft (r_in) out to r_out, floor, solid stone balustrade (1.05 m)."""
    k.revolve([(r_in, z - 1.2), (r_in + .15, z - .8), (r_in + .15, z - .7), (r_out - .3, z - .3), (r_out - .3, z - .25),
               (r_out, z), (r_out + .03, z)], segs, "MTrim", phase=math.pi / segs)
    k.revolve([(r_out + .03, z), (r_out + .03, z + 1.05), (r_out - .05, z + 1.05), (r_out - .05, z + .05)], segs, "MTrim", phase=math.pi / segs)
    k.revolve([(r_out - .05, z + .05), (r_floor, z + .05)], segs, "MMarble", phase=math.pi / segs)


def minaret(k, double, far=False):
    """Pencil minaret: pedestal, 12-sided shaft, one or two balconies, upper shaft (petek), lead cone, alem.
    +y is the entrance side (pedestal door); the alem's crescent opens towards -y (the qibla)."""
    segs = 8 if far else 12
    ph = math.pi / segs
    h2 = ML.MINARET_BASE / 2
    if far:
        k.box(-h2, h2, -h2, h2, 0, 7.4, "MWall", skip="z-")
    else:
        pedestal(k)
        # square -> 12-gon transition (pabuç): bottom ring on the square's outline
        top_r = 1.15
        for i in range(segs):
            a0, a1 = ph + TAU * i / segs, ph + TAU * (i + 1) / segs
            sq = lambda a: (h2 / max(abs(math.cos(a)), abs(math.sin(a))))
            p0 = (sq(a0) * math.cos(a0), sq(a0) * math.sin(a0), 7.4)
            p1 = (sq(a1) * math.cos(a1), sq(a1) * math.sin(a1), 7.4)
            q1 = (top_r * math.cos(a1), top_r * math.sin(a1), 8.8)
            q0 = (top_r * math.cos(a0), top_r * math.sin(a0), 8.8)
            am = (a0 + a1) / 2
            k.face([p0, p1, q1, q0], "MWall", (math.cos(am), math.sin(am), .6))
        k.quad((-h2, -h2, 7.4), (h2, -h2, 7.4), (h2, h2, 7.4), (-h2, h2, 7.4), "MTrim", (0, 0, 1))
    z_bal = [23.35, 34.0] if double else [23.35]
    r_shaft = [1.15, 1.0] if double else [1.15]
    z = 7.4 if far else 8.8
    rp = .95 if not double else .85
    for i, zb in enumerate(z_bal):
        r0 = r_shaft[i]
        k.revolve([(r0, z), (r0 - .05, zb - 1.2)], segs, "MWall", phase=ph)
        if far:
            k.prism((0, 0, zb - .6), "z", r0 + .6, 1.65, segs, "MTrim", caps=(True, True), phase=ph)
        else:
            balcony(k, zb, r0 - .05, r0 + .6, r_shaft[i + 1] if i + 1 < len(z_bal) else rp, segs)
        z = zb
    top = z + 5.1
    k.revolve([(rp, z), (rp, top)], segs, "MWall", phase=ph)
    if not far:
        for i in range(0, segs, 3):
            a = ph + TAU * (i + .5) / segs
            w = MB(R)
            w.face([(x, .01, zz) for x, zz in opening(-.11, .11, z + 1.4, z + 2.3, .62 * .22, 2)], "MIron", (0, 1, 0))
            k.merge(w, Matrix.Translation((rp * math.cos(math.pi / segs) * math.cos(a), rp * math.cos(math.pi / segs) * math.sin(a), 0)) @ Matrix.Rotation(a - math.pi / 2, 4, "Z"))
        k.revolve([(rp, top), (rp + .17, top + .15), (rp + .17, top + .3), (rp + .1, top + .3)], segs, "MTrim", phase=ph)
    else:
        k.prism((0, 0, top), "z", rp + .17, .3, segs, "MTrim", caps=(True, False), phase=ph)
    k.revolve([(rp + .1, top + .3), (0, top + .3 + (6.2 if double else 5.3))], segs, "MLead", phase=ph)
    cone_top = top + .3 + (6.2 if double else 5.3)
    if not far:
        alem(k, cone_top - .05, .95, crescent_dir=-1)
    return cone_top


def sadirvan(k):
    """Ablution fountain: octagonal marble platform, stone benches, basin body with brass taps, eight columns,
    lead eave and small dome with an alem."""
    ph = math.pi / 8
    k.prism((0, 0, 0), "z", 2.3, .25, 8, "MMarble", caps=(False, True), phase=ph)
    k.prism((0, 0, .25), "z", 1.4, .38, 8, "MTrim", caps=(False, True), phase=ph)
    k.prism((0, 0, .63), "z", 1.0, .62, 8, "MMarble", caps=(False, True), phase=ph)
    ap = 1.0 * math.cos(ph)
    for i in range(8):
        a = TAU * i / 8
        t = MB(R)
        t.box(-.03, .03, 0, .14, .9, .96, "MGold")
        t.box(-.03, .03, .1, .14, .82, .9, "MGold", skip="z+")
        k.merge(t, Matrix.Translation((ap * math.cos(a), ap * math.sin(a), 0)) @ Matrix.Rotation(a - math.pi / 2, 4, "Z"))
        c = (2.0 * math.cos(a + ph), 2.0 * math.sin(a + ph), .25)
        k.prism(c, "z", .1, 2.35, 6, "MMarble", caps=(False, False))
    k.revolve([(2.55, 2.6), (2.55, 2.75)], 8, "MTrim", phase=ph)
    k.revolve([(2.55, 2.6), (0.2, 2.6)][::-1], 8, "MWall", phase=ph)            # ceiling (faces down)
    k.revolve([(2.55, 2.75), (1.05, 3.35)], 8, "MLead", phase=ph)
    k.revolve(dome_prof(1.05, 3.35, .75, 3), 8, "MLead", smooth="sd")
    alem(k, 4.08, .45, crescent_dir=-1)


# ---------- the parts ----------
part("Mosque_Hall", hall)
part("Mosque_Cornice", cornice)
part("Mosque_Plinth", plinth)
part("Mosque_WallBay", wall_bay)
part("Mosque_WallBayLow", lower_tier)
part("Mosque_Oculus", oculus)
part("Mosque_Door", door)
part("Mosque_Dome", dome)
part("Mosque_HalfDome", half_dome)
part("Mosque_Turret", turret)
part("Mosque_SmallDome", small_dome)
part("Mosque_Portico", portico)
part("Mosque_PorticoEnd", portico_end)
part("Mosque_Column", column)
tops = {}
part("Mosque_Minaret", lambda k: tops.__setitem__("1", minaret(k, False)))
part("Mosque_Minaret2", lambda k: tops.__setitem__("2", minaret(k, True)))
part("Mosque_Sadirvan", sadirvan)
part("Mosque_Alem", lambda k: alem(k, 0, 1.0, crescent_dir=1))
part("Mosque_Dome_Far", dome_far)
part("Mosque_HalfDome_Far", lambda k: half_dome(k, far=True))
part("Mosque_Minaret_Far", lambda k: minaret(k, False, far=True))
part("Mosque_Minaret2_Far", lambda k: minaret(k, True, far=True))

for n, t in parts:
    print(f"[make_mosque] {n}: {t} tris")
print("[make_mosque] minaret cone tops:", {k: round(v, 2) for k, v in tops.items()})
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_mosque] exported", OUT)
