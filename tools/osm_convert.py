#!/usr/bin/env python3
"""Converts a raw Overpass JSON extract into the compact map file the game reads (docs/HARITA_OSM.md).

Python 3 port of tools/osm-convert.ps1 (standard library only). With the same arguments it writes the same bytes as
the PowerShell script under Windows PowerShell 5.1; that is why the arithmetic below mimics PowerShell:
  * ConvertFrom-Json (JavaScriptSerializer) reads lat/lon as System.Decimal, so coordinates are computed in decimal
    (double operands are converted to decimal with 15 significant digits) and rounded half-to-even to 2 places;
    they are written with exactly two decimals ("550.60").
  * area vertices pass through [Math]::Min/Max(double, ...) and so become doubles, written like .NET's "R" format
    ("244.4", "540").
  * string comparisons (-eq, -contains, hashtable keys) are case-insensitive.
Local metres: x east, z north, origin at (lat0, lon0), equirectangular projection (fine at this scale).

Rectangle mode (default, identical to the .ps1): content is kept inside the square |x|,|z| <= half (+ margins).
Polygon mode (--boundary): the same margins are measured from a boundary polygon grown by --buffer metres instead;
"half" becomes the half-size of the square around the origin that holds that region, and the boundary ring is added
to the output as "boundary" (flat x,z list) and "buffer" (Unity's JsonUtility ignores fields it does not know).

Usage (repo root):
  python3 tools/osm_convert.py --in data/osm/huzurevleri_1km.osm.json --half 500 --out <file>
  python3 tools/osm_convert.py --in data/osm/huzurevleri_tam.osm.json --boundary data/osm/huzurevleri_sinir.geojson \
      --buffer 50 --lat0 ... --lon0 ... --name HuzurevleriTam --out data/osm/HuzurevleriTam.json
Data (c) OpenStreetMap katkıda bulunanlar, ODbL 1.0.
"""
import argparse
import decimal
import json
import math
import os
import re
import sys
from decimal import Decimal

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CTX = decimal.Context(prec=28, rounding=decimal.ROUND_HALF_EVEN)
decimal.setcontext(CTX)
CENT = Decimal("0.01")

CAR_KINDS = {"motorway", "trunk", "primary", "secondary", "tertiary", "residential", "unclassified", "living_street",
             "motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link"}
AREA_KIND = {"park": "park", "grass": "grass", "playground": "playground", "pitch": "pitch", "garden": "park",
             "recreation_ground": "park", "cemetery": "cemetery", "construction": "construction",
             "farmland": "farmland", "meadow": "grass", "parking": "parking", "scrub": "grass"}


# ---------- PowerShell / .NET emulation ----------
def ieq(a, b):
    """PowerShell -eq on strings: case-insensitive; $null never equals a string."""
    return isinstance(a, str) and a.lower() == b


def truthy(v):
    """PowerShell truthiness of a JSON value (strings: non-empty)."""
    if v is None:
        return False
    if isinstance(v, (str, list, dict)):
        return len(v) > 0 or isinstance(v, dict)
    if isinstance(v, bool):
        return v
    return v != 0


def to_dec(v):
    """A double operand meeting a decimal in PowerShell: System.Decimal(double) keeps 15 significant digits."""
    if isinstance(v, Decimal):
        return v
    if isinstance(v, int):
        return Decimal(v)
    return Decimal(format(v, ".15g"))


def try_parse_int(s):
    """[int]::TryParse: optional whitespace and sign, digits; 0 on failure or overflow."""
    if not isinstance(s, str):
        return 0
    m = re.fullmatch(r"\s*([+-]?)(\d+)\s*", s)
    if not m:
        return 0
    v = int(m.group(1) + m.group(2))
    return v if -2**31 <= v < 2**31 else 0


def net_double(v):
    """.NET Framework double.ToString("R"): G15 if it round-trips, else G17; E notation outside 1e-5..1e15."""
    v = float(v)
    if v == 0:
        return "0"
    s = format(v, ".15g")
    if float(s) != v:
        s = format(v, ".17g")
    if "e" in s:
        mant, exp = s.split("e")
        e = int(exp)
        s = "%sE%s%02d" % (mant, "-" if e < 0 else "+", abs(e))
    return s


def net_decimal(d):
    """System.Decimal.ToString(InvariantCulture): keeps the scale (550.60); no exponent, no negative zero."""
    s = format(d, "f")
    if d.is_zero() and s.startswith("-"):
        s = s[1:]
    return s


class Dbl(float):
    """Marks a value that PowerShell holds as a double (serialised with the "R" format)."""


_JS_ESC = {'"': '\\"', "\\": "\\\\", "\b": "\\b", "\f": "\\f", "\n": "\\n", "\r": "\\r", "\t": "\\t",
           "<": "\\u003c", ">": "\\u003e", "'": "\\u0027", "&": "\\u0026"}


def js_string(s):
    """JavaScriptSerializer string escaping (what Windows PowerShell 5.1's ConvertTo-Json uses)."""
    out = []
    for ch in s:
        if ch in _JS_ESC:
            out.append(_JS_ESC[ch])
        elif ord(ch) < 0x20:
            out.append("\\u%04x" % ord(ch))
        else:
            out.append(ch)
    return '"' + "".join(out) + '"'


def dump(v):
    if isinstance(v, bool):
        return "true" if v else "false"
    if v is None:
        return "null"
    if isinstance(v, Dbl):
        return net_double(v)
    if isinstance(v, Decimal):
        return net_decimal(v)
    if isinstance(v, int):
        return str(v)
    if isinstance(v, float):
        return net_double(v)
    if isinstance(v, str):
        return js_string(v)
    if isinstance(v, dict):
        return "{" + ",".join(js_string(k) + ":" + dump(x) for k, x in v.items()) + "}"
    if isinstance(v, (list, tuple)):
        return "[" + ",".join(dump(x) for x in v) + "]"
    raise TypeError(type(v))


# ---------- geometry for polygon mode ----------
def load_boundary(path):
    """Outer rings (lon, lat) of a GeoJSON Polygon/MultiPolygon (Feature, FeatureCollection or bare geometry)."""
    with open(path, encoding="utf-8") as f:
        g = json.load(f)
    if g.get("type") == "FeatureCollection":
        g = g["features"][0]
    if g.get("type") == "Feature":
        g = g["geometry"]
    if g["type"] == "Polygon":
        return [g["coordinates"][0]]
    if g["type"] == "MultiPolygon":
        return [p[0] for p in g["coordinates"]]
    raise ValueError("boundary must be a Polygon or MultiPolygon")


class Region:
    """Boundary rings in local metres; inside(x, z, m) = in a ring or within buffer + m of its edge."""

    def __init__(self, rings, buffer):
        self.rings = rings
        self.buffer = buffer
        xs = [p[0] for r in rings for p in r]
        zs = [p[1] for r in rings for p in r]
        self.bbox = (min(xs), min(zs), max(xs), max(zs))
        self.segs = [(r[i][0], r[i][1], r[(i + 1) % len(r)][0], r[(i + 1) % len(r)][1])
                     for r in rings for i in range(len(r))]

    def contains(self, x, z):
        inside = False
        for r in self.rings:
            j = len(r) - 1
            for i in range(len(r)):
                xi, zi = r[i]
                xj, zj = r[j]
                if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi:
                    inside = not inside
                j = i
        return inside

    def dist(self, x, z):
        best = float("inf")
        for ax, az, bx, bz in self.segs:
            dx, dz = bx - ax, bz - az
            l2 = dx * dx + dz * dz
            t = 0.0 if l2 == 0 else max(0.0, min(1.0, ((x - ax) * dx + (z - az) * dz) / l2))
            ex, ez = ax + t * dx - x, az + t * dz - z
            d = ex * ex + ez * ez
            if d < best:
                best = d
        return math.sqrt(best)

    def inside(self, x, z, m):
        x, z = float(x), float(z)
        reach = self.buffer + m
        x0, z0, x1, z1 = self.bbox
        if x < x0 - reach or x > x1 + reach or z < z0 - reach or z > z1 + reach:
            return False
        return self.contains(x, z) or self.dist(x, z) <= reach


# ---------- conversion ----------
def convert(a):
    with open(a.inp, "rb") as f:
        j = json.loads(f.read().decode("utf-8"), parse_float=Decimal)
    lat0, lon0, half = float(a.lat0), float(a.lon0), float(a.half)
    kx = 111320.0 * math.cos(lat0 * math.pi / 180)
    kz = 110574.0
    dkx, dkz, dlat0, dlon0 = to_dec(kx), to_dec(kz), to_dec(lat0), to_dec(lon0)

    def get_xz(n):
        lon, lat = n["lon"], n["lat"]
        if isinstance(lon, Decimal) and isinstance(lat, Decimal):
            return [((lon - dlon0) * dkx).quantize(CENT), ((lat - dlat0) * dkz).quantize(CENT)]
        # an integer coordinate would make PowerShell compute in double (never seen in Overpass output)
        return [Dbl(round((float(lon) - lon0) * kx * 100) / 100), Dbl(round((float(lat) - lat0) * kz * 100) / 100)]

    region = None
    if a.boundary:
        rings = []
        for ring in load_boundary(a.boundary):
            pts = [((lon - lon0) * kx, (lat - lat0) * kz) for lon, lat in ring]
            if pts[0] == pts[-1]:
                pts = pts[:-1]
            rings.append(pts)
        region = Region(rings, a.buffer)

    def test_in(x, z, m):
        if region is not None:
            return region.inside(x, z, m)
        return abs(x) <= half + m and abs(z) <= half + m

    by_id = {}
    # nodes come twice (tagged "out body" and bare "out skel" for way members): keep the tagged copy
    for e in j["elements"]:
        if e.get("type") == "node" and (truthy(e.get("tags")) or int(e["id"]) not in by_id):
            by_id[int(e["id"])] = e

    nodes, node_index = [], {}

    def get_node_index(nid):
        if nid in node_index:
            return node_index[nid]
        n = by_id[nid]
        p = get_xz(n)
        t = n.get("tags")
        o = {"x": p[0], "z": p[1],
             "sig": bool(t is not None and ieq(t.get("highway"), "traffic_signals")),
             "cross": bool(t is not None and (ieq(t.get("highway"), "crossing") or truthy(t.get("crossing"))))}
        nodes.append(o)
        node_index[nid] = len(nodes) - 1
        return node_index[nid]

    roads, buildings, areas = [], [], []
    for w in j["elements"]:
        if w.get("type") != "way" or not truthy(w.get("tags")):
            continue
        t = w["tags"]
        hw = t.get("highway")
        if truthy(hw) and isinstance(hw, str) and hw.lower() in CAR_KINDS and not ieq(t.get("area"), "yes"):
            # keep runs of nodes inside the cut (+60 m so roads leave the map instead of ending at its edge)
            run = []

            def flush():
                if len(run) >= 2:
                    lanes = try_parse_int(t["lanes"].split(";")[0]) if truthy(t.get("lanes")) else 0
                    roads.append({"name": str(t.get("name") or ""), "kind": str(hw), "lanes": lanes,
                                  "oneway": bool(ieq(t.get("oneway"), "yes") or ieq(t.get("junction"), "roundabout")),
                                  "nodes": list(run)})
                run.clear()

            for nid in w["nodes"]:
                n = by_id.get(int(nid))
                if not n:
                    flush()
                    continue
                p = get_xz(n)
                if test_in(p[0], p[1], 60):
                    run.append(get_node_index(int(nid)))
                else:
                    flush()
            flush()
            continue
        wn = w["nodes"]
        closed = len(wn) >= 4 and wn[0] == wn[-1]
        if not closed:
            continue
        pts, cx, cz, ok = [], 0, 0, True
        for i in range(len(wn) - 1):
            n = by_id.get(int(wn[i]))
            if not n:
                ok = False
                break
            p = get_xz(n)
            pts += [p[0], p[1]]
            cx += p[0]
            cz += p[1]
        if not ok:
            continue
        cnt = len(pts) // 2
        cx /= cnt
        cz /= cnt
        if truthy(t.get("building")):
            if not test_in(cx, cz, 0):
                continue
            lv = try_parse_int(t["building:levels"]) if truthy(t.get("building:levels")) else 0
            buildings.append({"kind": str(t["building"]), "name": str(t.get("name") or ""), "levels": lv,
                              "pts": pts})
            continue
        k = None
        for key in (t.get("leisure"), t.get("landuse"), t.get("natural"), t.get("amenity")):
            if truthy(key) and isinstance(key, str) and key.lower() in AREA_KIND:
                k = AREA_KIND[key.lower()]
                break
        if k and test_in(cx, cz, 40):
            # clamp far-out vertices of big parks to the map edge (polygon mode: to the region's box + 40 m)
            if region is None:
                lo = [Dbl(-half - 40)] * 2
                hi = [Dbl(half + 40)] * 2
            else:
                x0, z0, x1, z1 = region.bbox
                r = region.buffer + 40
                lo, hi = [Dbl(x0 - r), Dbl(z0 - r)], [Dbl(x1 + r), Dbl(z1 + r)]
            pts = [Dbl(max(lo[i % 2], min(hi[i % 2], float(v)))) for i, v in enumerate(pts)]
            areas.append({"kind": k, "name": str(t.get("name") or ""), "levels": 0, "pts": pts})

    trees, lamps, stops, shops = [], [], [], []
    for n in j["elements"]:
        if n.get("type") != "node" or not truthy(n.get("tags")):
            continue
        p = get_xz(n)
        if not test_in(p[0], p[1], 0):
            continue
        t = n["tags"]
        if ieq(t.get("natural"), "tree"):
            trees += [p[0], p[1]]
        elif ieq(t.get("highway"), "street_lamp"):
            lamps += [p[0], p[1]]
        elif ieq(t.get("highway"), "bus_stop") or ieq(t.get("public_transport"), "platform"):
            stops.append({"x": p[0], "z": p[1], "kind": "bus_stop", "name": str(t.get("name") or "")})
        elif truthy(t.get("shop")) or truthy(t.get("amenity")):
            k = str(t["shop"]) if truthy(t.get("shop")) else str(t["amenity"])
            shops.append({"x": p[0], "z": p[1], "kind": k, "name": ""})   # brand names are not used in the game

    if region is not None:
        x0, z0, x1, z1 = region.bbox
        half = math.ceil(max(abs(x0), abs(x1), abs(z0), abs(z1)) + region.buffer)
    m = {"name": a.name, "source": "© OpenStreetMap katkıda bulunanlar (ODbL)", "lat0": Dbl(lat0),
         "lon0": Dbl(lon0), "half": Dbl(half),
         "nodes": nodes, "roads": roads, "buildings": buildings, "areas": areas,
         "trees": trees, "lamps": lamps, "stops": stops, "shops": shops}
    if region is not None:
        ring = max(region.rings, key=len)
        m["buffer"] = Dbl(region.buffer)
        m["boundary"] = [Dbl(round(c, 2)) for p in ring for c in p]
    text = dump(m)
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with open(a.out, "wb") as f:
        f.write(text.encode("utf-8"))   # UTF-8 without BOM, like the .ps1
    print("map: nodes=%d roads=%d buildings=%d areas=%d trees=%d stops=%d shops=%d -> %s (%d KB)" % (
        len(nodes), len(roads), len(buildings), len(areas), len(trees) // 2, len(stops), len(shops), a.out,
        round(len(text) / 1024)))


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("--in", dest="inp", default="data/osm/huzurevleri.osm.json")
    p.add_argument("--out", default="unity/SariDolmus/Assets/Resources/Map/Huzurevleri.json")
    p.add_argument("--name", default="Huzurevleri")
    p.add_argument("--lat0", type=float, default=37.0381461)
    p.add_argument("--lon0", type=float, default=35.2789157)
    p.add_argument("--half", type=float, default=300, help="playable half-size in metres (rectangle mode)")
    p.add_argument("--boundary", help="GeoJSON polygon (lon/lat): clip to it instead of the square")
    p.add_argument("--buffer", type=float, default=0, help="metres the boundary polygon is grown by (polygon mode)")
    a = p.parse_args(argv)
    if not os.path.isabs(a.inp):
        a.inp = os.path.join(ROOT, a.inp)
    if not os.path.isabs(a.out):
        a.out = os.path.join(ROOT, a.out)
    if a.boundary and not os.path.isabs(a.boundary):
        a.boundary = os.path.join(ROOT, a.boundary)
    convert(a)


if __name__ == "__main__":
    sys.exit(main())
