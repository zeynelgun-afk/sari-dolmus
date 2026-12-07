"""
Modular parts for the Adana apartment blocks of the real map (OsmCity): Unity lays them along every wall of a building's
real footprint, floor by floor (World/BuildingKit.cs). Output: Resources/Models/BuildingKit.fbx, one mesh object per
part, all at the origin.

Part frame (Blender): x along the wall, +y out of the wall (Unity: the wall's outward normal), z up; origin at the
bottom centre of the part on the building's footprint line. The plastered face sits D = 0.12 m in front of that
line: the code-built shell wall (with its painted windows, what far buildings show) stays behind it, hidden.
Bays are W = 3.4 m wide, the ground floor GF = 3.6 m and the upper floors FH = 3.0 m high (OsmCity's numbers).

Material names are roles; Unity swaps in the building's own materials (plaster colour, glass tint, sign colour...):
    KWall KStone KPane KFrame KSill KTrim KShutter KRail KSlab KBalPanel KBalGlass KAC KDark KMetal KShopFrame
    KShopPane KSign KAwning KKepenk KDoor KBlue KRoof KSolar KTank KTankBlack
Add-on parts (shutters, AC unit, balcony rails, sign board, awning, kepenk) sit on a base part with the same matrix.

    blender -b --factory-startup --python-exit-code 1 --python blender/make_building_kit.py -- [--out <fbx>] [--blend <blend>]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bpy  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/BuildingKit.fbx")))
BLEND = sd.arg("--blend")

W, D, GF, FH = 3.4, 0.12, 3.6, 3.0
HW = W / 2

sd.reset()
R = {
    "KWall": sd.mat("KWall", 0xE8DCC4, .9), "KStone": sd.mat("KStone", 0x9A9590, .85), "KPane": sd.mat("KPane", 0x5D6F82, .05, .6),
    "KFrame": sd.mat("KFrame", 0xEEEEEA, .5), "KSill": sd.mat("KSill", 0xD8D2C6, .7), "KTrim": sd.mat("KTrim", 0xD0CABD, .7),
    "KShutter": sd.mat("KShutter", 0xE0DDD5, .6), "KRail": sd.mat("KRail", 0x2D3035, .4, .6), "KSlab": sd.mat("KSlab", 0xBDB7AC, .9),
    "KBalPanel": sd.mat("KBalPanel", 0xF0E6D2, .9), "KBalGlass": sd.mat("KBalGlass", 0x9FB6C8, .05, .3), "KAC": sd.mat("KAC", 0xE9E9E6, .5),
    "KDark": sd.mat("KDark", 0x303236, .6), "KMetal": sd.mat("KMetal", 0x6E7378, .4, .7), "KShopFrame": sd.mat("KShopFrame", 0x2A2D33, .5, .3),
    "KShopPane": sd.mat("KShopPane", 0x8D9BA8, .05, .6), "KSign": sd.mat("KSign", 0xC8452F, .5), "KAwning": sd.mat("KAwning", 0x2F7D5B, .8),
    "KKepenk": sd.mat("KKepenk", 0xA7ABB0, .5, .6), "KDoor": sd.mat("KDoor", 0x5A3E2B, .6), "KBlue": sd.mat("KBlue", 0x1E5FB4, .5),
    "KRoof": sd.mat("KRoof", 0x8D8A86, .9), "KSolar": sd.mat("KSolar", 0x1F3550, .2, .5), "KTank": sd.mat("KTank", 0xEEEEEE, .4, .3),
    "KTankBlack": sd.mat("KTankBlack", 0x222326, .7),
}
parts = []


def part(name, fn):
    k = sd.KitMesh(R)
    fn(k)
    o = k.build(name)
    parts.append((name, k.tris()))
    return o


# ---------- windows ----------
WX, WZ0, WZ1 = .65, 1.02, 2.46           # upper floor window opening (matches the painted window of the far shell)


def window(k, x0, x1, z0, z1, mull=True, sill=True):
    """Opening already cut: frame, glass and a sill below."""
    k.rect_y(x0, x1, z0, z1, .03, "KPane")
    k.frame(x0, x1, z0, z1, .06, .06, "KFrame", mullions=((x0 + x1) / 2,) if mull else ())
    if sill:
        k.box(x0 - .07, x1 + .07, D - .02, D + .07, z0 - .06, z0 + .01, "KSill", skip="y-z-x-x+")   # front + top only


def u_window(k):
    k.wall_with_holes(-HW, HW, 0, FH, D, [(-WX, WX, WZ0, WZ1)], "KWall", reveal=D - .02)
    window(k, -WX, WX, WZ0, WZ1)


def u_balcony(k):
    """French door (left) and a window (right) behind a balcony slab; the rail is a separate add-on part."""
    door, win = (-1.15, -.3, .11, 2.4), (.0, 1.15, 1.0, 2.4)
    k.wall_with_holes(-HW, HW, 0, FH, D, [door, win], "KWall", reveal=D - .02)
    x0, x1, z0, z1 = door
    k.rect_y(x0, x1, z0, z1, .03, "KPane")
    k.frame(x0, x1, z0, z1, .06, .06, "KFrame", transoms=(1.0,))
    k.rect_y(x0 + .06, x1 - .06, z0 + .06, .97, .061, "KFrame")      # door's lower panel
    window(k, *win, mull=True, sill=False)
    # slab: top at floor + 0.11, out to 1.25 m (FacadeLife hangs laundry, dishes and pots from these numbers)
    k.box(-1.5, 1.5, D - .02, 1.25, -.07, .11, "KSlab", skip="y-")


def x_shutter(k, closed):
    """Roller shutter (panjur): its box in the head of the window opening and the slatted curtain, part or all down."""
    k.box(-WX, WX, .02, .1, WZ1 - .17, WZ1, "KShutter", skip="y-z+x-x+")
    bottom = WZ0 if closed else WZ1 - .62
    n = 6 if closed else 3
    hgt = (WZ1 - .17 - bottom) / n
    for i in range(n):
        za = bottom + i * hgt
        # each slat leans out a little at its bottom edge: the curtain reads as slats in sun and shade
        k.quad((-WX + .01, .085, za), (WX - .01, .085, za), (WX - .01, .07, za + hgt), (-WX + .01, .07, za + hgt), "KShutter", (0, 1, .1))


def x_ac(k):
    """Split air-conditioner outdoor unit beside the window on two brackets."""
    x0, x1, z0, z1, y1 = .8, 1.56, 1.16, 1.7, D + .3
    k.box(x0, x1, D, y1, z0, z1, "KAC", skip="y-")
    cx, cz = x0 + .29, (z0 + z1) / 2
    k.face([(cx + math.cos(a) * .2, y1 + .004, cz + math.sin(a) * .2) for a in [i * math.pi / 4 for i in range(8)]], "KDark", (0, 1, 0))
    k.rect_y(x1 - .16, x1 - .04, z0 + .08, z1 - .08, y1 + .004, "KDark")
    for bx in (x0 + .08, x1 - .1):
        k.box(bx, bx + .03, D, y1 + .02, z0 - .05, z0, "KMetal", skip="y-")


def x_rail_iron(k):
    k.box(-1.5, 1.5, 1.18, 1.25, 1.07, 1.13, "KRail")
    k.box(-1.5, 1.5, 1.2, 1.24, .17, .21, "KRail", skip="z-")
    # balusters: front and one side face only (flat bars; ~100 triangles per balcony instead of 170)
    for i in range(12):
        x = -1.38 + i * (2.76 / 11)
        k.box(x - .012, x + .012, 1.205, 1.23, .21, 1.07, "KRail", skip="z-z+y-x-")
    for s in (-1, 1):   # side rails back to the wall
        x = s * 1.47
        k.box(x - .02, x + .02, D, 1.18, 1.07, 1.13, "KRail", skip="y-y+z-")
        k.box(x - .012, x + .012, .7 - .012, .7 + .012, .11, 1.07, "KRail", skip="z-z+y-")


def x_rail_glass(k):
    k.box(-1.5, 1.5, 1.18, 1.25, 1.07, 1.12, "KRail")
    k.box(-1.46, 1.46, 1.2, 1.215, .14, 1.07, "KBalGlass", skip="z-z+x-x+")
    for s in (-1, 1):
        x = s * 1.47
        k.box(x - .025, x + .025, D, 1.25, .11, 1.12, "KRail", skip="y-z-")
        k.box(x - .01, x + .006, D, 1.18, .14, 1.07, "KBalGlass", skip="y-z-z+y+")
    for x in (-.5, .5):
        k.box(x - .02, x + .02, 1.19, 1.24, .11, 1.07, "KRail", skip="z-z+")


def x_rail_solid(k):
    k.box(-1.5, 1.5, 1.13, 1.25, .11, 1.08, "KBalPanel", skip="z-")
    for s in (-1, 1):
        x0, x1 = (1.38, 1.5) if s > 0 else (-1.5, -1.38)
        k.box(x0, x1, D, 1.13, .11, 1.08, "KBalPanel", skip="y-z-y+")
    k.box(-1.52, 1.52, 1.11, 1.27, 1.08, 1.12, "KTrim", skip="z-")


# ---------- ground floor ----------
SX, SZ1 = 1.45, 2.85                     # shop opening


def g_shop(k):
    k.wall_with_holes(-HW, HW, 0, GF, D, [(-SX, SX, 0, SZ1)], "KStone", reveal=D - .02, reveal_role="KShopFrame")
    k.rect_y(-SX, .5, .38, SZ1, .03, "KShopPane")                            # showcase
    k.rect_y(.5, SX, 0, SZ1, .03, "KShopPane")                               # glazed door + fanlight
    k.rect_y(-SX, .5, 0, .38, .05, "KShopFrame")                            # stall riser under the showcase
    k.frame(-SX, SX, 0, SZ1, .06, .07, "KShopFrame", mullions=(.5,), transoms=(2.36,))
    k.frame(.5, SX, 0, 2.36, .065, .05, "KShopFrame")                       # the door leaf
    k.box(.62, .65, .065, .1, .9, 1.5, "KMetal", skip="y-")                 # door handle bar


def x_sign(k):
    """Shop sign board: front at 0.175 (FacadeLife's lettering stands at 0.186)."""
    k.box(-1.46, 1.46, D, .175, 2.975, 3.525, "KSign", skip="y-")


def x_awning(k):
    """Fabric awning over the showcase, sloping down and out, with a valance."""
    z0, z1, y1 = 2.9, 2.55, 1.35
    k.quad((-1.4, D, z0), (1.4, D, z0), (1.4, y1, z1), (-1.4, y1, z1), "KAwning", (0, .25, 1))
    k.quad((-1.4, D, z0), (1.4, D, z0), (1.4, y1, z1), (-1.4, y1, z1), "KAwning", (0, -.25, -1))
    k.box(-1.4, 1.4, y1 - .01, y1 + .01, z1 - .2, z1, "KAwning", skip="z+")
    for s in (-1, 1):
        x = s * 1.4
        k.face([(x, D, z0), (x, y1, z1), (x, y1, z1 - .2)], "KAwning", (s, 0, 0))
        k.face([(x, D, z0), (x, y1, z1), (x, y1, z1 - .2)], "KAwning", (-s, 0, 0))
        k.box(x - .015, x + .015, D, y1, z0 - .45, z0 - .42, "KMetal", skip="y-")   # folding arm


def x_kepenk(k):
    """Closed rolling steel shutter (kepenk) over the shop opening, its box at the top."""
    n, z1 = 11, SZ1 - .16
    h = z1 / n
    for i in range(n):
        za = i * h
        k.quad((-SX + .01, .095, za), (SX - .01, .095, za), (SX - .01, .095, za + h * .5), (-SX + .01, .095, za + h * .5), "KKepenk", (0, 1, -.15))
        k.quad((-SX + .01, .095, za + h * .5), (SX - .01, .095, za + h * .5), (SX - .01, .08, za + h), (-SX + .01, .08, za + h), "KKepenk", (0, 1, .2))
    k.box(-SX, SX, .02, .13, z1, SZ1, "KKepenk", skip="y-z+x-x+")
    k.box(-.15, .15, .095, .12, .25, .32, "KDark", skip="y-")              # padlock bracket


def g_entrance(k):
    """Apartment entrance: glazed double door with a fanlight, concrete canopy, step, blue address plate."""
    hx, hz = .8, 2.75
    k.wall_with_holes(-HW, HW, 0, GF, D, [(-hx, hx, 0, hz)], "KStone", reveal=D - .02)
    k.rect_y(-hx, hx, 0, hz, .03, "KPane")
    k.frame(-hx, hx, 0, hz, .06, .08, "KDoor", mullions=(0,), transoms=(2.28,))
    for s in (-1, 1):   # lower panels of the two leaves
        k.rect_y(min(0, s * hx) + (.04 if s > 0 else .08), max(0, s * hx) - (.08 if s > 0 else .04), .08, .95, .061, "KDoor")
        k.box(s * .12 - .015, s * .12 + .015, .065, .1, .95, 1.35, "KMetal", skip="y-")
    k.box(-1.2, 1.2, D - .02, 1.1, 2.85, 3.0, "KSlab", skip="y-")
    k.box(-1.0, 1.0, D - .02, .62, 0, .14, "KStone", skip="y-z-")
    k.box(.98, 1.28, D, D + .02, 2.0, 2.2, "KBlue", skip="y-")
    k.box(-1.22, -1.0, D, D + .03, 1.3, 1.62, "KMetal", skip="y-")          # intercom


def g_window(k):
    """Ground floor flat's window (not a shop): higher sill, iron bars."""
    z0, z1 = 1.2, 2.6
    k.wall_with_holes(-HW, HW, 0, GF, D, [(-WX, WX, z0, z1)], "KStone", reveal=D - .02)
    window(k, -WX, WX, z0, z1)
    for x in (-.48, -.16, .16, .48):
        k.box(x - .012, x + .012, D + .03, D + .055, z0 - .03, z1 + .03, "KRail", skip="y-z-z+")
    for z in (z0 + .25, z1 - .25):
        k.box(-WX - .03, WX + .03, D + .055, D + .07, z - .012, z + .012, "KRail", skip="y-")


def plain(role, h):
    """1 m wide plain piece of wall (scaled along x in Unity to fill what no bay fits into)."""
    return lambda k: k.rect_y(-.5, .5, 0, h, D, role)


# ---------- trims, corners ----------
def band(k):
    """Floor band over the shop storey, 1 m long (scaled to the wall), placed at GF - 0.02."""
    k.box(-.5, .5, -.05, .24, 0, .16, "KTrim", skip="y-x-x+")


def cornice(k):
    """Top of the wall, 1 m long: frieze (0.45), projecting cornice, parapet up to 1.1 above the last floor's top + 0.6."""
    k.rect_y(-.5, .5, 0, .45, D, "KWall")
    k.box(-.5, .5, -.05, .34, .45, .62, "KTrim", skip="y-x-x+")
    k.rect_y(-.5, .5, .62, 1.1, D, "KWall")
    k.rect_y(-.5, .5, .62, 1.1, -.15, "KWall", back=True)
    k.box(-.5, .5, -.18, D + .04, 1.1, 1.16, "KTrim", skip="z-x-x+")


def pilaster(role):
    """Corner pilaster 0.44 m square, 1 m high (scaled in height)."""
    return lambda k: k.box(-.22, .22, -.22, .22, 0, 1, role, skip="z-z+")


# ---------- roof ----------
def r_solar(k):
    """Thermosiphon solar water heater facing +y (south in Unity): two tilted collectors, the tank above, legs."""
    tilt = math.radians(36)
    L = 1.9
    dy, dz = math.cos(tilt) * L, math.sin(tilt) * L
    for x0, x1 in ((-1.0, -.04), (.04, 1.0)):
        y0, z0 = .9, .25
        a, b, c, d = (x0, y0, z0), (x1, y0, z0), (x1, y0 - dy, z0 + dz), (x0, y0 - dy, z0 + dz)
        k.quad(a, b, c, d, "KSolar", (0, math.sin(tilt), math.cos(tilt)))
        k.quad(a, b, c, d, "KMetal", (0, -math.sin(tilt), -math.cos(tilt)))
        k.quad((x0, y0, z0), (x1, y0, z0), (x1, y0, z0 - .05), (x0, y0, z0 - .05), "KMetal", (0, 1, 0))
    k.prism((-1.1, .9 - dy - .1, .25 + dz + .2), "x", .3, 2.2, 8, "KTank", phase=math.pi / 8)
    for x in (-.95, .95):
        k.box(x - .03, x + .03, -.5, -.44, 0, .25 + dz, "KMetal", skip="z-")
        k.box(x - .03, x + .03, .84, .9, 0, .25, "KMetal", skip="z-")


def r_tank(k):
    """Plastic water tank on a low stand."""
    k.box(-.6, .6, -.6, .6, 0, .2, "KMetal", skip="z-")
    k.prism((0, 0, .2), "z", .55, 1.15, 10, "KTankBlack", caps=(False, True))
    k.prism((0, 0, 1.35), "z", .18, .08, 8, "KTankBlack", caps=(False, True))


def r_antenna(k):
    k.prism((0, 0, 0), "z", .025, 3.2, 6, "KMetal", caps=(False, True))
    for z, w in ((2.6, .9), (2.9, .7), (3.15, .5)):
        k.box(-.01, .01, -w / 2, w / 2, z - .01, z + .01, "KMetal")
    k.box(-.4, .4, -.01, .01, 2.35, 2.37, "KMetal")


def r_penthouse(k):
    """Stair / lift housing on the roof (3.2 x 3.6 x 2.6 m) with a door facing +y and a small window."""
    x0, x1, y0, y1, h = -1.6, 1.6, -1.8, 1.8, 2.6
    k.wall_with_holes(x0, x1, 0, h, y1, [(-.45, .45, 0, 2.1), (.8, 1.3, 1.5, 2.0)], "KWall", reveal=.06)
    k.rect_y(-.45, .45, 0, 2.1, y1 - .06, "KDoor")
    k.rect_y(.8, 1.3, 1.5, 2.0, y1 - .06, "KPane")
    k.rect_y(x0, x1, 0, h, y0, "KWall", back=True)
    k.quad((x0, y0, 0), (x0, y1, 0), (x0, y1, h), (x0, y0, h), "KWall", (-1, 0, 0))
    k.quad((x1, y0, 0), (x1, y1, 0), (x1, y1, h), (x1, y0, h), "KWall", (1, 0, 0))
    k.box(x0 - .12, x1 + .12, y0 - .12, y1 + .12, h, h + .16, "KSlab")
    k.box(-.6, .6, y1, y1 + .7, 2.25, 2.33, "KSlab", skip="y-")          # door canopy


def r_rail(k):
    """Terrace railing segment, 2 m (scaled along the wall), standing on the parapet cap."""
    for x in (-1.0, 1.0):
        k.box(x - .025, x + .025, -.05, 0, 0, .95, "KRail", skip="z-")
    k.box(-1.0, 1.0, -.05, 0, .9, .95, "KRail", skip="x-x+")
    k.box(-1.0, 1.0, -.04, -.01, .45, .48, "KRail", skip="x-x+")


part("U_Window", u_window)
part("U_Balcony", u_balcony)
part("X_Shutter", lambda k: x_shutter(k, False))
part("X_ShutterClosed", lambda k: x_shutter(k, True))
part("X_AC", x_ac)
part("X_RailIron", x_rail_iron)
part("X_RailGlass", x_rail_glass)
part("X_RailSolid", x_rail_solid)
part("G_Shop", g_shop)
part("X_Sign", x_sign)
part("X_Awning", x_awning)
part("X_Kepenk", x_kepenk)
part("G_Entrance", g_entrance)
part("G_Window", g_window)
part("P_Wall", plain("KWall", 1))
part("P_Stone", plain("KStone", 1))
part("K_Band", band)
part("K_Cornice", cornice)
part("C_Pilaster", pilaster("KWall"))
part("C_PilasterStone", pilaster("KStone"))
part("R_Solar", r_solar)
part("R_Tank", r_tank)
part("R_Antenna", r_antenna)
part("R_Penthouse", r_penthouse)
part("R_Rail", r_rail)

for n, t in parts:
    print(f"[make_building_kit] {n}: {t} tris")
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_building_kit] exported", OUT)
