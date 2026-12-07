"""
Front-garden walls of the apartment blocks (and the mosque courtyards) of the real map. Output:
Resources/Models/GardenKit.fbx, one mesh object per part, all at the origin. docs/BAHCE_DUVARI.md has the sizes, roles
and the placement rule proposal.

Part frame (Blender): x along the wall, +y out towards the street (Unity +z), z up; origin on the ground at the middle
of the wall's centre line (walls are 0.2 m thick, y -0.1..0.1). Wall segments are 2 m long (x -1..1) and are made to be
scaled along x between 1.5 and 2.5 m (only bar spacing changes); they have no end faces: a run always starts and ends
with a pier (Garden_Pier / Garden_PierLow), a gate post or a building wall.
Material names are roles (Unity swaps in its own; FBX colours are only for the preview):
    GPaint (plastered wall: the building's own plaster colour)  GStone (stone cladding, kerbs)  GCoping (harpuşta /
    coping, pier caps)  GIron (dark railing, gates)  GLeaf (hedge, plants)  GFlower  GSoil  GPlate (name plate face)

    blender -b --factory-startup --python-exit-code 1 --python blender/make_garden_kit.py -- [--out <fbx>] [--blend <blend>]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import sdlib as sd  # noqa: E402
import bpy  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.abspath(sd.arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/GardenKit.fbx")))
BLEND = sd.arg("--blend")

sd.reset()
R = {
    "GPaint": sd.mat("GPaint", 0xE6D9BF, .9), "GStone": sd.mat("GStone", 0xA99C86, .85), "GCoping": sd.mat("GCoping", 0xD9D3C7, .7),
    "GIron": sd.mat("GIron", 0x26282B, .45, .6), "GLeaf": sd.mat("GLeaf", 0x3F6B2E, .8), "GFlower": sd.mat("GFlower", 0xD9435B, .6),
    "GSoil": sd.mat("GSoil", 0x5A4532, 1.0), "GPlate": sd.mat("GPlate", 0x1E5FB4, .4),
}
T = .1           # half wall thickness
parts = []


def part(name, fn):
    k = sd.KitMesh(R, uv_m=1.0)
    fn(k)
    k.build(name)
    parts.append((name, k.tris()))


def wall(k, z0, z1, role):
    """Front and back faces of a 2 m wall slice (no top: the coping covers it, no ends: piers do)."""
    k.rect_y(-1, 1, z0, z1, T, role)
    k.rect_y(-1, 1, z0, z1, -T, role, back=True)


def coping(k, z, w=.14, h=.06, ridge=.05, role="GCoping"):
    """Harpuşta: cap slightly wider than the wall with a shallow ridge (front, back, two slopes)."""
    k.rect_y(-1, 1, z, z + h, w, role)
    k.rect_y(-1, 1, z, z + h, -w, role, back=True)
    k.quad((-1, w, z + h), (1, w, z + h), (1, 0, z + h + ridge), (-1, 0, z + h + ridge), role, (0, 1, 3))
    k.quad((-1, -w, z + h), (1, -w, z + h), (1, 0, z + h + ridge), (-1, 0, z + h + ridge), role, (0, -1, 3))
    k.quad((-1, -w, z), (1, -w, z), (1, -T, z), (-1, -T, z), role, (0, 0, -1))      # drip edges under the overhang
    k.quad((-1, T, z), (1, T, z), (1, w, z), (-1, w, z), role, (0, 0, -1))


def flat_bar(k, x, z0, z1, w=.018, role="GIron"):
    """Square-section iron bar drawn as front + back faces (reads as a bar from both sides at ~10 tris less)."""
    k.rect_y(x - w / 2, x + w / 2, z0, z1, w / 2, role)
    k.rect_y(x - w / 2, x + w / 2, z0, z1, -w / 2, role, back=True)


def rail(k, z, h=.04, w=.03, x0=-1, x1=1):
    k.box(x0, x1, -w / 2, w / 2, z, z + h, "GIron", skip="x-x+")


def wall_rail(k):
    """(a) 0.6 m plastered wall + coping, iron railing to 1.5 m (13 bars)."""
    wall(k, 0, .6, "GPaint")
    coping(k, .6)
    rail(k, .74); rail(k, 1.44)
    for i in range(13):
        flat_bar(k, -.9 + i * .15, .71, 1.5)


def wall_stone(k):
    """(b) 0.75 m stone-clad wall, flat stone coping, wrought iron (ferforje) with spear tips."""
    wall(k, 0, .75, "GStone")
    k.box(-1, 1, -.14, .14, .75, .82, "GCoping", skip="z-x-x+")
    rail(k, .9); rail(k, 1.42)
    for i in range(11):
        x = -.9 + i * .18
        flat_bar(k, x, .82, 1.6)
        for s in (1, -1):                                         # spear tip as a flat diamond, both sides
            k.face([(x - .035, s * .012, 1.6), (x, s * .012, 1.56), (x + .035, s * .012, 1.6), (x, s * .012, 1.7)], "GIron", (0, s, 0))


def wall_solid(k):
    """(c) 1.6 m solid plastered block wall on a stone base band, coping."""
    wall(k, 0, .3, "GStone")
    wall(k, .3, 1.6, "GPaint")
    coping(k, 1.6)


def wall_low(k):
    """(d) 0.5 m low wall with coping only."""
    wall(k, 0, .5, "GPaint")
    coping(k, .5)


def pier(h, role="GPaint"):
    """Corner / end pier (baba) 0.4 x 0.4 m, harpuşta cap: slab + pyramid."""
    def fn(k):
        k.box(-.2, .2, -.2, .2, 0, h, role, skip="z-z+")
        k.box(-.25, .25, -.25, .25, h, h + .07, "GCoping", skip="")
        top = (0, 0, h + .2)
        for a, b, n in (((-.25, -.25), (.25, -.25), (0, -1)), ((.25, -.25), (.25, .25), (1, 0)), ((.25, .25), (-.25, .25), (0, 1)), ((-.25, .25), (-.25, -.25), (-1, 0))):
            k.face([(a[0], a[1], h + .07), (b[0], b[1], h + .07), top], "GCoping", (n[0], n[1], .7))
    return fn


def leaf(k, x0, x1, h, bars, frame="GIron"):
    """Gate leaf in the wall plane: frame, bars, a mid rail."""
    w = .04
    k.box(x0, x1, -.02, .02, .05, .05 + w, frame, skip="x-x+")
    k.box(x0, x1, -.02, .02, h - w, h, frame, skip="x-x+")
    k.box(x0, x1, -.02, .02, h * .55, h * .55 + .03, frame, skip="x-x+")
    k.box(x0, x0 + w, -.02, .02, .05, h, frame, skip="z-z+")
    k.box(x1 - w, x1, -.02, .02, .05, h, frame, skip="z-z+")
    for i in range(bars):
        flat_bar(k, x0 + (x1 - x0) * (i + 1) / (bars + 1), .05 + w, h - w, .016)


def gate(k):
    """Pedestrian gate, single iron leaf 1.1 m (opening x -0.55..0.55, hinge at x = -0.55), 1.5 m; latch on the right."""
    leaf(k, -.55, .55, 1.5, 7)
    k.box(.42, .5, .02, .06, .95, 1.05, "GIron", skip="y-")


def gate_car(k):
    """Vehicle gate, two iron leaves of 1.5 m (opening x -1.5..1.5), 1.6 m, solid lower panel."""
    for x0, x1 in ((-1.5, -.01), (.01, 1.5)):
        leaf(k, x0, x1, 1.6, 8)
        k.rect_y(x0 + .04, x1 - .04, .09, .55, .015, "GIron")
        k.rect_y(x0 + .04, x1 - .04, .09, .55, -.015, "GIron", back=True)


def hedge(k):
    """Clipped hedge (şimşir / kurtbağrı), 2 m x 0.6 m x 0.9 m with a rounded top; ends closed (a hedge run may end)."""
    w, h = .3, .9
    prof = [(-w, 0), (-w, h - .12), (-w + .1, h), (w - .1, h), (w, h - .12), (w, 0)]
    for (y0, z0), (y1, z1) in zip(prof, prof[1:]):
        k.quad((-1, y0, z0), (1, y0, z0), (1, y1, z1), (-1, y1, z1), "GLeaf", (0, -(z1 - z0), y1 - y0))   # outward of the profile
    for x, n in ((-1, -1), (1, 1)):
        k.face([(x, y, z) for y, z in prof], "GLeaf", (n, 0, 0))


def flowerbed(k):
    """Small flower bed 1.5 x 0.6 m: stone kerb, soil, six plant clumps with flowers."""
    for x0, x1, y0, y1 in ((-.75, .75, -.3, -.24), (-.75, .75, .24, .3), (-.75, -.69, -.24, .24), (.69, .75, -.24, .24)):
        k.box(x0, x1, y0, y1, 0, .18, "GStone", skip="z-")
    k.quad((-.69, -.24, .14), (.69, -.24, .14), (.69, .24, .14), (-.69, .24, .14), "GSoil", (0, 0, 1))
    for i in range(6):
        x, y = -.5 + (i % 3) * .5, (-.1 if i < 3 else .1) + (.03 if i % 2 else -.03)
        k.prism((x, y, .14), "z", .13, .16, 5, "GLeaf", caps=(False, False), r1=.1)
        k.prism((x, y, .3), "z", .1, .06, 5, "GFlower", caps=(False, True), r1=.05)


def name_plate(k):
    """Apartment name plate 0.6 x 0.35 m, 3 cm thick, facing +y; origin at the middle of its bottom edge, back at y = 0
    (put it on a pier face or the wall face; the lettering is Unity's TextMesh in front of y = 0.032)."""
    k.box(-.3, .3, 0, .03, 0, .35, "GStone", skip="y-y+")
    k.rect_y(-.3, .3, 0, .35, .03, "GPlate")


part("Garden_WallRail", wall_rail)
part("Garden_WallStone", wall_stone)
part("Garden_WallSolid", wall_solid)
part("Garden_WallLow", wall_low)
part("Garden_Pier", pier(1.6))
part("Garden_PierStone", pier(1.6, "GStone"))
part("Garden_PierLow", pier(.65))
part("Garden_Gate", gate)
part("Garden_GateCar", gate_car)
part("Garden_Hedge", hedge)
part("Garden_Flowerbed", flowerbed)
part("Garden_NamePlate", name_plate)

for n, t in parts:
    print(f"[make_garden_kit] {n}: {t} tris")
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
sd.export_fbx(OUT)
print("[make_garden_kit] exported", OUT)
