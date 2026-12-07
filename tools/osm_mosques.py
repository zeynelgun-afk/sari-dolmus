"""Mosque side file of the whole-neighbourhood map: unity/SariDolmus/Assets/Resources/Map/HuzurevleriTamCamiler.json.

Finds the mosques of the raw OpenStreetMap extract (closed ways with amenity=place_of_worship + religion=muslim, or
building=mosque), keeps those that are buildings of the game map (same polygon, matched by its coordinates), runs the
Blender assembly rule (blender/mosque_layout.py) on each footprint and writes every part placement and the solid boxes.
The main map JSON and its building indices stay untouched (OsmCity reads this file next to it; docs/CAMI_MODELI.md).

Run from the repo root:  python3 tools/osm_mosques.py [--out <json>]
"""
import argparse, json, math, os, sys

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(REPO, "tools"))
sys.path.insert(0, os.path.join(REPO, "blender"))
import osm_convert as oc      # noqa: E402  (the converter's exact coordinate rounding)
import mosque_layout as ML    # noqa: E402
import osm_clearance as OC    # noqa: E402  (the game's carriageway + sidewalk bands)

LAT0, LON0 = 37.0411119, 35.2812096          # HuzurevleriTam origin (docs/HARITA_OSM.md)
RAW = os.path.join(REPO, "data/osm/huzurevleri_tam.osm.json")
GAME = os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Map/HuzurevleriTam.json")
OUT = os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Map/HuzurevleriTamCamiler.json")
KAABA = (21.422487, 39.826206)


def bearing(lat1, lon1, lat2, lon2):
    p1, p2, dl = math.radians(lat1), math.radians(lat2), math.radians(lon2 - lon1)
    y = math.sin(dl) * math.cos(p2)
    x = math.cos(p1) * math.sin(p2) - math.sin(p1) * math.cos(p2) * math.cos(dl)
    return math.degrees(math.atan2(y, x)) % 360


def seg_d(px, pz, a, b):
    dx, dz = b[0] - a[0], b[1] - a[1]
    l2 = dx * dx + dz * dz
    t = 0 if l2 == 0 else max(0, min(1, ((px - a[0]) * dx + (pz - a[1]) * dz) / l2))
    return math.hypot(a[0] + t * dx - px, a[1] + t * dz - pz)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=OUT)
    args = ap.parse_args()
    raw = json.loads(open(RAW, "rb").read().decode("utf-8"), parse_float=oc.Decimal)
    game = json.load(open(GAME, encoding="utf-8"))

    kx = 111320.0 * math.cos(LAT0 * math.pi / 180); kz = 110574.0
    dkx, dkz, dlat0, dlon0 = oc.to_dec(kx), oc.to_dec(kz), oc.to_dec(LAT0), oc.to_dec(LON0)
    nodes = {}
    for e in raw["elements"]:
        if e["type"] == "node":
            nodes[int(e["id"])] = e

    def xz(n):
        return (float(((n["lon"] - dlon0) * dkx).quantize(oc.CENT)), float(((n["lat"] - dlat0) * dkz).quantize(oc.CENT)))

    # game buildings by their exact coordinates (the converter writes centimetres)
    gkey = {tuple(round(float(v), 2) for v in b["pts"]): i for i, b in enumerate(game["buildings"])}

    qb = bearing(LAT0, LON0, *KAABA)
    qv = (math.sin(math.radians(qb)), math.cos(math.radians(qb)))   # game axes: x east, z north

    # obstacles for the şadırvan: other buildings, roads (lanes + parking + 3 m of kerb and sidewalk), map edge
    gn = game["nodes"]
    roads = []
    for r in game["roads"]:
        pts = [(gn[k]["x"], gn[k]["z"]) for k in r["nodes"]]
        lanes = r["lanes"] if r["lanes"] > 0 else 2
        lf, lb = (lanes, 0) if r["oneway"] else (max(1, lanes // 2), max(1, lanes - max(1, lanes // 2)))
        hw = (lf + lb) * 3.2 / 2 + .3 + (2.2 if not r["oneway"] and r["kind"] in ("residential", "unclassified", "living_street") else 0)
        roads.append((pts, hw + 3.0))
    polys = [[(b["pts"][i], b["pts"][i + 1]) for i in range(0, len(b["pts"]), 2)] for b in game["buildings"]]
    ring = game["boundary"]; ring = [(ring[i], ring[i + 1]) for i in range(0, len(ring), 2)]

    def poly_d(p, x, z):
        if ML.inside(p, x, z):
            return 0.0
        return min(seg_d(x, z, p[i], p[(i + 1) % len(p)]) for i in range(len(p)))

    streets = OC.Streets(game)

    def make_free(own):
        def free(x, z, r):
            if streets.clearance(x, z) < r + .5:
                return False
            for pts, hw in roads:
                for i in range(len(pts) - 1):
                    if seg_d(x, z, pts[i], pts[i + 1]) < hw + r:
                        return False
            for p in polys + [own]:
                if abs(p[0][0] - x) < 200 and abs(p[0][1] - z) < 200 and poly_d(p, x, z) < r + .8:
                    return False
            return ML.inside(ring, x, z) or poly_d(ring, x, z) <= game["buffer"]
        return free

    bad = []
    out = dict(name="HuzurevleriTamCamiler", map="HuzurevleriTam", source="© OpenStreetMap katkıda bulunanlar (ODbL)",
               qibla=round(qb, 2), qiblaX=round(qv[0], 5), qiblaZ=round(qv[1], 5), mosques=[])
    for e in raw["elements"]:
        t = e.get("tags") or {}
        if e["type"] != "way" or not (t.get("amenity") == "place_of_worship" and t.get("religion") == "muslim" or t.get("building") == "mosque"):
            continue
        wn = e["nodes"]
        if wn[0] != wn[-1] or any(int(n) not in nodes for n in wn):
            continue
        pts = [xz(nodes[int(n)]) for n in wn[:-1]]
        gi = gkey.get(tuple(round(v, 2) for q in pts for v in q))
        if gi is None:
            continue   # not a building of the game map (outside the boundary + 50 m cut, e.g. İşseverler Camii)
        L = ML.layout(pts, qv, key=int(e["id"]), free=make_free(pts), clear=streets.clearance)
        # rule: no part may stand on a carriageway or sidewalk (ground outline of every part, 0.3 m margin)
        near = (1e9, None)
        for p in L["parts"]:
            x0, x1, z0, z1 = ML.PART_EXTENT[p["p"]]
            a = math.radians(p["yaw"]); c, s_ = math.cos(a), math.sin(a)
            for u in (x0, (x0 + x1) / 2, x1):
                for v in (z0, (z0 + z1) / 2, z1):
                    lx, lz = u * p["sx"], v * p["sz"]
                    d = streets.clearance(p["x"] + lx * c + lz * s_, p["z"] - lx * s_ + lz * c)
                    if d < near[0]:
                        near = (d, p["p"])
        for b in L["boxes"]:
            a = math.radians(b["yaw"]); c, s_ = math.cos(a), math.sin(a)
            for u in (-.5, .5):
                for v in (-.5, .5):
                    lx, lz = u * b["sx"], v * b["sz"]
                    d = streets.clearance(b["x"] + lx * c + lz * s_, b["z"] - lx * s_ + lz * c)
                    if d < near[0]:
                        near = (d, "box " + b["kind"])
        print("    nearest to the street: %s %.2f m" % (near[1], near[0]))
        if near[0] < .3:
            bad.append("%s: %s %.2f m from the street" % (t.get("name"), near[1], near[0]))
        out["mosques"].append(dict(
            osm="way/%d" % int(e["id"]), name=t.get("name") or game["buildings"][gi]["name"] or "Cami", building=gi, inMap=True,
            check=[round(v, 2) for v in (pts[0][0], pts[0][1], pts[1][0], pts[1][1])],
            area=L["info"]["area"], fx=L["info"]["fx"], fz=L["info"]["fz"], hallH=L["info"]["hallH"], domeR=L["info"]["domeR"],
            minarets=L["info"]["minarets"], sadirvan=L["info"]["sadirvan"] is not None,
            pts=[round(v, 2) for p in pts for v in p], parts=L["parts"], boxes=L["boxes"]))
        print("%-28s building %-4d parts %3d boxes %d minarets %d sadirvan %s" % (
            t.get("name"), gi, len(L["parts"]), len(L["boxes"]), L["info"]["minarets"], L["info"]["sadirvan"] is not None))
    if bad:
        sys.exit("street clearance rule broken:\n  " + "\n  ".join(bad))
    out["mosques"].sort(key=lambda m: m["building"])
    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, separators=(",", ":"))
    print("written %s (%d mosques, %d KB)" % (args.out, len(out["mosques"]), os.path.getsize(args.out) // 1024))


if __name__ == "__main__":
    main()
