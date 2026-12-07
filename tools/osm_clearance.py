"""Road + sidewalk clearance of the whole-neighbourhood map, the way the game builds them (Core/RoadNet.cs, World/OsmCity.cs):
edges split at shared nodes, width = lanes x 3.2 + 0.6 (+ 2 x 2.2 parking on two-way side streets unless the strip runs
into a building: RoadNet.FitToBuildings), junction fill radius = widest arm / 2 + 2.5 at nodes with 3+ arms, sidewalk
2.8 m beyond the asphalt. clearance(x, z) > 0: that far outside every carriageway and sidewalk band (metres).
Used by tools/osm_mosques.py (nothing of a mosque may stand on the street)."""
import math

LANE_W, PARK_W, SW = 3.2, 2.2, 2.8


def _inside(poly, x, z):
    ins = False; j = len(poly) - 1
    for i in range(len(poly)):
        xi, zi = poly[i]; xj, zj = poly[j]
        if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi:
            ins = not ins
        j = i
    return ins


def _seg(px, pz, a, b):
    dx, dz = b[0] - a[0], b[1] - a[1]; l2 = dx * dx + dz * dz
    t = 0 if l2 == 0 else max(0, min(1, ((px - a[0]) * dx + (pz - a[1]) * dz) / l2))
    return math.hypot(a[0] + t * dx - px, a[1] + t * dz - pz)


class Streets:
    def __init__(self, game):
        gn = game["nodes"]
        uses = {}
        for r in game["roads"]:
            for k in r["nodes"]:
                uses[k] = uses.get(k, 0) + 1
        polys = [[(b["pts"][i], b["pts"][i + 1]) for i in range(0, len(b["pts"]), 2)] for b in game["buildings"] if len(b["pts"]) >= 6]
        cell = 32.0
        bgrid = {}
        for bi, p in enumerate(polys):
            xs = [q[0] for q in p]; zs = [q[1] for q in p]
            for cx in range(int(math.floor(min(xs) / cell)), int(math.floor(max(xs) / cell)) + 1):
                for cz in range(int(math.floor(min(zs) / cell)), int(math.floor(max(zs) / cell)) + 1):
                    bgrid.setdefault((cx, cz), []).append(bi)

        def in_building(x, z):
            for bi in bgrid.get((int(math.floor(x / cell)), int(math.floor(z / cell))), ()):
                if _inside(polys[bi], x, z):
                    return True
            return False

        self.edges = []          # (pts, half width)
        node_edges = {}
        for r in game["roads"]:
            start = 0
            nodes = r["nodes"]
            for i in range(1, len(nodes)):
                if uses.get(nodes[i], 0) < 2 and i < len(nodes) - 1:
                    continue
                pts = [(gn[k]["x"], gn[k]["z"]) for k in nodes[start:i + 1]]
                lanes = r["lanes"] if r["lanes"] > 0 else 2
                if r["oneway"]:
                    lf, lb = lanes, 0
                else:
                    lf = max(1, lanes // 2); lb = max(1, lanes - lf)
                w = (lf + lb) * LANE_W + .6
                park = (not r["oneway"]) and r["kind"] in ("residential", "unclassified", "living_street")
                if park:
                    w += 2 * PARK_W
                    inner, outer = (lf + lb) * LANE_W / 2 + .3 + .4, w / 2 - .2
                    hit = False
                    L = sum(math.hypot(pts[k + 1][0] - pts[k][0], pts[k + 1][1] - pts[k][1]) for k in range(len(pts) - 1))
                    s = 0.0
                    while s <= L and not hit:
                        # point at s
                        acc = 0.0
                        for k in range(len(pts) - 1):
                            sl = math.hypot(pts[k + 1][0] - pts[k][0], pts[k + 1][1] - pts[k][1])
                            if acc + sl >= s or k == len(pts) - 2:
                                t = 0 if sl == 0 else min(1, (s - acc) / sl)
                                cx = pts[k][0] + (pts[k + 1][0] - pts[k][0]) * t; cz = pts[k][1] + (pts[k + 1][1] - pts[k][1]) * t
                                tx, tz = ((pts[k + 1][0] - pts[k][0]) / sl, (pts[k + 1][1] - pts[k][1]) / sl) if sl else (1, 0)
                                break
                            acc += sl
                        rx, rz = tz, -tx
                        for side in (-1, 1):
                            off = inner
                            while off <= outer + .01 and not hit:
                                if in_building(cx + rx * side * off, cz + rz * side * off):
                                    hit = True
                                off += .9
                        s += 2.0
                    if hit:
                        w -= 2 * PARK_W
                L = sum(math.hypot(pts[k + 1][0] - pts[k][0], pts[k + 1][1] - pts[k][1]) for k in range(len(pts) - 1))
                if L > .5 and nodes[start] != nodes[i]:
                    self.edges.append((pts, w / 2))
                    for nk in (nodes[start], nodes[i]):
                        node_edges.setdefault(nk, []).append(w)
                start = i
        self.fills = [((gn[k]["x"], gn[k]["z"]), max(ws) / 2 + 2.5) for k, ws in node_edges.items() if len(ws) >= 3]

    def clearance(self, x, z):
        """Metres from (x, z) to the nearest carriageway or sidewalk (negative: on it)."""
        best = 1e9
        for pts, hw in self.edges:
            if abs(pts[0][0] - x) > 400 or abs(pts[0][1] - z) > 400:
                continue
            for k in range(len(pts) - 1):
                best = min(best, _seg(x, z, pts[k], pts[k + 1]) - hw - SW)
        for (nx, nz), r in self.fills:
            best = min(best, math.hypot(nx - x, nz - z) - r - SW)
        return best
