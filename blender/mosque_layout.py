"""
Mosque assembly rule: turns a real footprint (OpenStreetMap polygon, game metres: x east, z north) into a list of
Mosque.fbx parts (blender/make_mosque.py) with their placement, plus solid boxes for colliders / far stand-ins.

Pure Python (no bpy): the Blender preview (blender/tools/mosque_preview.py) and the map side-file generator use the same
code, so what the preview shows is what the game gets. docs/CAMI_MODELI.md explains the rule in words.

Placement convention (Unity, the same as World/BuildingKit.cs `Kit.Add`):
    position (x, y, z) in game metres, y up;
    rotation Quaternion.Euler(0, yaw, 0): the part's +z (Blender +y, "out of the wall") points along (sin yaw, cos yaw)
        in (x, z), its +x along (cos yaw, -sin yaw) (= RoadNet.Right of the +z direction);
    scale (sx, sy, sz) in the part's own axes: sx along the wall, sy up, sz out.
    band: 0 always, 1 near (kit band, LazyCells), 2 far stand-in (same place as the near parts it replaces).
"""
import math

# ---------- part dimensions (make_mosque.py builds the parts to these numbers) ----------
BAY_W = 3.4             # Mosque_WallBay / Mosque_WallBayLow width (window pair centred)
BAY_MIN_H = 7.6         # wall height a two-tier bay needs (upper window head 6.9 + cornice)
LOW_MIN_H = 4.6         # wall height the one-tier bay needs (tympanum top 4.05)
OCULUS_MIN_H = 10.0     # walls this high also get a round window over every bay ...
OCULUS_DROP = 1.9       # ... centred this far below the wall top
DOME_TOP = 1.58         # Mosque_Dome: crown (alem foot) per unit radius; plinth octagon circumradius 1.12
HALF_TOP = 1.30         # Mosque_HalfDome crown per unit radius
PORTICO_W, PORTICO_D, PORTICO_H, PORTICO_TOP = 4.0, 5.0, 6.0, 6.35   # one bay at scale 1 (ceiling 6.0, roof top 6.35)
PORTICO_COL = 4.7       # front column line (unit depth)
SMALL_TOP = 1.25        # Mosque_SmallDome crown per unit radius
TURRET_TOP = 2.9        # Mosque_Turret height per unit radius
MINARET_BASE = 2.9      # pedestal side
MINARET_H = {"Mosque_Minaret": 35.9, "Mosque_Minaret2": 47.45}
MINARET_PEDESTAL = 7.4  # pedestal height (collider box)
SADIRVAN_R = 2.5        # eave radius
ALEM_H = 1.95           # Mosque_Alem height at scale 1
DOOR_W = 2.6            # surround width of Mosque_Door

TWO_MINARETS_AREA = 650.0   # footprints at least this big get two double-balcony minarets

# ground extent of each part at scale 1 in its own frame (x0, x1, z0, z1; z = out of the wall), from Mosque.fbx
# (blender bounds); tools/osm_mosques.py checks every part against the streets with these
PART_EXTENT = {
    "Mosque_Alem": (-0.16, 0.16, -0.42, 0.24),
    "Mosque_Column": (-0.36, 0.36, -0.36, 0.36),
    "Mosque_Cornice": (-0.50, 0.50, -0.10, 0.32),
    "Mosque_Dome": (-1.06, 1.06, -1.06, 1.06),
    "Mosque_Dome_Far": (-1.03, 1.03, -1.03, 1.03),
    "Mosque_Door": (-1.60, 1.60, 0.00, 1.40),
    "Mosque_HalfDome": (-1.05, 1.05, -0.80, 1.05),
    "Mosque_HalfDome_Far": (-1.00, 1.00, -0.80, 0.96),
    "Mosque_Hall": (-0.50, 0.50, -0.50, 0.50),
    "Mosque_Minaret": (-1.72, 1.72, -1.72, 1.72),
    "Mosque_Minaret2": (-1.72, 1.72, -1.72, 1.72),
    "Mosque_Minaret2_Far": (-1.62, 1.62, -1.62, 1.62),
    "Mosque_Minaret_Far": (-1.62, 1.62, -1.62, 1.62),
    "Mosque_Oculus": (-0.69, 0.69, 0.00, 0.12),
    "Mosque_Plinth": (-0.50, 0.50, 0.00, 0.07),
    "Mosque_Portico": (-2.02, 2.02, 0.00, 5.40),
    "Mosque_PorticoEnd": (-0.30, 0.30, 0.00, 5.40),
    "Mosque_Sadirvan": (-2.36, 2.36, -2.36, 2.36),
    "Mosque_SmallDome": (-1.02, 1.02, -1.02, 1.02),
    "Mosque_Turret": (-1.03, 1.03, -1.03, 1.03),
    "Mosque_WallBay": (-0.81, 0.81, 0.00, 0.18),
    "Mosque_WallBayLow": (-0.81, 0.81, 0.00, 0.18),
}


# ---------- small geometry ----------
def _hull(p):
    p = sorted(set(map(tuple, p)))
    if len(p) < 3:
        return p
    cr = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for q in p:
        while len(lo) >= 2 and cr(lo[-2], lo[-1], q) <= 0:
            lo.pop()
        lo.append(q)
    for q in reversed(p):
        while len(up) >= 2 and cr(up[-2], up[-1], q) <= 0:
            up.pop()
        up.append(q)
    return lo[:-1] + up[:-1]


def min_rect(poly):
    """Minimum-area oriented rectangle: (cx, cz, ux, uz) with u one of its axes."""
    h = _hull(poly)
    best = None
    for i in range(len(h)):
        ax, az = h[i]
        bx, bz = h[(i + 1) % len(h)]
        L = math.hypot(bx - ax, bz - az)
        if L < 1e-6:
            continue
        ux, uz = (bx - ax) / L, (bz - az) / L
        us = [(q[0] - ax) * ux + (q[1] - az) * uz for q in h]
        vs = [-(q[0] - ax) * uz + (q[1] - az) * ux for q in h]
        a = (max(us) - min(us)) * (max(vs) - min(vs))
        if best is None or a < best[0]:
            mu, mv = (max(us) + min(us)) / 2, (max(vs) + min(vs)) / 2
            best = (a, ax + ux * mu - uz * mv, az + uz * mu + ux * mv, ux, uz)
    return best[1:]


def area(poly):
    return abs(sum(poly[i][0] * poly[(i + 1) % len(poly)][1] - poly[(i + 1) % len(poly)][0] * poly[i][1]
                   for i in range(len(poly))) / 2)


def inside(poly, x, z):
    ins = False
    j = len(poly) - 1
    for i in range(len(poly)):
        xi, zi = poly[i]
        xj, zj = poly[j]
        if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi:
            ins = not ins
        j = i
    return ins


def yaw_of(dx, dz):
    return math.degrees(math.atan2(dx, dz))


def _snap(vals, tol=1.2):
    vals = sorted(vals)
    groups = [[vals[0]]]
    for v in vals[1:]:
        if v - groups[-1][-1] <= tol:
            groups[-1].append(v)
        else:
            groups.append([v])
    return [sum(g) / len(g) for g in groups]


def _rects(lp, ok=None):
    """Rectilinear decomposition of a footprint given in the qibla frame (a along qibla, b across): the hall
    (largest, squarest inscribed rectangle) and the other pieces as merged rectangles (a0, a1, b0, b1).
    ok(a, b): extra test for a cell (clear of the street); where some cell fails it, the grid is refined to 1 m so the
    blocks can step back from the sidewalk."""
    A = _snap([p[0] for p in lp])
    B = _snap([p[1] for p in lp])
    test = (lambda a, b: inside(lp, a, b) and ok(a, b)) if ok else (lambda a, b: inside(lp, a, b))
    if ok and (any(not ok(*q) for q in lp) or any(inside(lp, (A[i] + A[i + 1]) / 2, (B[j] + B[j + 1]) / 2) and not ok((A[i] + A[i + 1]) / 2, (B[j] + B[j + 1]) / 2)
                                                  for i in range(len(A) - 1) for j in range(len(B) - 1))):
        def fine(v):
            out = [v[0]]
            for x in v[1:]:
                n = max(1, int(round((x - out[-1]) / 1.0)))
                out += [out[-1] + (x - out[-1]) * k / n for k in range(1, n + 1)]
            return out
        A, B = fine(A), fine(B)
        refined = True
    else:
        refined = False
    na, nb = len(A) - 1, len(B) - 1
    cell = [[test((A[i] + A[i + 1]) / 2, (B[j] + B[j + 1]) / 2) and
             (not ok or all(ok(a, b) for a in (A[i], A[i + 1]) for b in (B[j], B[j + 1]))) for j in range(nb)] for i in range(na)]
    S = [[0] * (nb + 1) for _ in range(na + 1)]
    for i in range(na):
        for j in range(nb):
            S[i + 1][j + 1] = S[i][j + 1] + S[i + 1][j] - S[i][j] + (1 if cell[i][j] else 0)
    best = None
    for i0 in range(na):
        for i1 in range(i0 + 1, na + 1):
            for j0 in range(nb):
                for j1 in range(j0 + 1, nb + 1):
                    if S[i1][j1] - S[i0][j1] - S[i1][j0] + S[i0][j0] != (i1 - i0) * (j1 - j0):
                        continue
                    d, w = A[i1] - A[i0], B[j1] - B[j0]
                    sc = d * w * min(d, w) / max(d, w)
                    if best is None or sc > best[0]:
                        best = (sc, i0, i1, j0, j1)
    _, i0, i1, j0, j1 = best
    hall = (A[i0], A[i1], B[j0], B[j1])
    used = [[cell[i][j] and not (i0 <= i < i1 and j0 <= j < j1) for j in range(nb)] for i in range(na)]
    # runs along b per a-row, then merge rows with the same run
    runs = []
    for i in range(na):
        j = 0
        while j < nb:
            if used[i][j]:
                k = j
                while k < nb and used[i][k]:
                    k += 1
                runs.append([i, i + 1, j, k])
                j = k
            else:
                j += 1
    merged = []
    for r in runs:
        for m in merged:
            if m[1] == r[0] and m[2] == r[2] and m[3] == r[3]:
                m[1] = r[1]
                break
        else:
            merged.append(r)
    annex = [(A[m[0]], A[m[1]], B[m[2]], B[m[3]]) for m in merged]
    mw = 2.5 if refined else 1.2   # stepped back from a street: no thin slivers along it
    annex = [r for r in annex if r[1] - r[0] >= mw and r[3] - r[2] >= mw]
    return hall, annex


def _hash(key, k):
    """Deterministic 0..1 (the game uses MatLib.Hash; this only picks the minaret side and is stored in the file)."""
    h = (key * 2654435761 + k * 40503) & 0xFFFFFFFF
    h ^= h >> 15
    h = (h * 2246822519) & 0xFFFFFFFF
    h ^= h >> 13
    return (h & 0xFFFFFF) / float(0x1000000)


def _minus(iv, cuts):
    """Interval iv minus a list of intervals."""
    out = [iv]
    for c0, c1 in cuts:
        nxt = []
        for a, b in out:
            if c1 <= a or c0 >= b:
                nxt.append((a, b))
                continue
            if c0 > a:
                nxt.append((a, c0))
            if c1 < b:
                nxt.append((c1, b))
        out = nxt
    return [(a, b) for a, b in out if b - a > 1e-3]


# ---------- the rule ----------
STREET_MARGIN = 1.0   # every block stays this far from carriageway and sidewalk: cornice (0.32) and portico eaves (0.4) overhang


def layout(poly, qibla, key=0, free=None, clear=None):
    """poly: footprint [(x, z)...] in game metres; qibla: unit (x, z) towards Mecca; key: stable id (OSM way id);
    free(x, z, r) -> bool: is a disc of radius r on the ground clear of roads and other buildings (for the şadırvan;
    None = never place one); clear(x, z) -> metres to the nearest carriageway / sidewalk (None = no streets): the
    blocks keep STREET_MARGIN from them (the OSM outline of some mosques runs onto the sidewalk), the minaret goes to
    the corner farther from the street, the door steps stay off it. Returns dict(parts=[...], boxes=[...], info={...})."""
    cx, cz, ux, uz = min_rect(poly)
    qx, qz = qibla
    cands = [(ux, uz), (-ux, -uz), (-uz, ux), (uz, -ux)]
    fx, fz = max(cands, key=lambda c: c[0] * qx + c[1] * qz)
    sx_, sz_ = fz, -fx                                # s = RoadNet.Right(f): to the right when facing the mihrab
    loc = lambda p: ((p[0] - cx) * fx + (p[1] - cz) * fz, (p[0] - cx) * sx_ + (p[1] - cz) * sz_)
    W2 = lambda a, b: (cx + fx * a + sx_ * b, cz + fz * a + sz_ * b)
    lp = [loc(p) for p in poly]
    total_area = area(poly)

    parts, boxes = [], []

    def put(name, a, b, y, d, sx=1.0, sy=1.0, sz=1.0, band=1):
        """d: the part's +z as a (da, db) direction in the qibla frame."""
        x, z = W2(a, b)
        wx, wz = fx * d[0] + sx_ * d[1], fz * d[0] + sz_ * d[1]
        parts.append(dict(p=name, x=round(x, 3), y=round(y, 3), z=round(z, 3), yaw=round(yaw_of(wx, wz), 2),
                          sx=round(sx, 4), sy=round(sy, 4), sz=round(sz, 4), band=band))

    def box(r, h, kind):
        a0, a1, b0, b1 = r
        x, z = W2((a0 + a1) / 2, (b0 + b1) / 2)
        boxes.append(dict(kind=kind, x=round(x, 3), z=round(z, 3), yaw=round(yaw_of(fx, fz), 2),
                          sx=round(b1 - b0, 3), sz=round(a1 - a0, 3), h=round(h, 3)))

    okc = (lambda a, b: clear(*W2(a, b)) >= STREET_MARGIN) if clear else None
    hall, annex = _rects(lp, okc)
    a0, a1, b0, b1 = hall

    # ---- portico (son cemaat yeri): the front block when the footprint has one, else carved from the hall front
    portico = None
    front = [r for r in annex if abs(r[1] - a0) < .6 and min(r[3], b1) - max(r[2], b0) >= 6]
    if front:
        fr = max(front, key=lambda r: min(r[3], b1) - max(r[2], b0))
        if fr[1] - fr[0] >= 3.5 and fr[3] - fr[2] >= 7:
            P = min(6.0, fr[1] - fr[0])
            portico = (fr[0], fr[0] + P, fr[2], fr[3])
            annex.remove(fr)
            if fr[1] - (fr[0] + P) > 1.0:
                annex.append((fr[0] + P, fr[1], fr[2], fr[3]))
    if portico is None and a1 - a0 >= 14:
        P = max(4.0, min(6.0, .2 * (a1 - a0)))
        portico = (a0, a0 + P, b0, b1)
        a0 += P
    D, W = a1 - a0, b1 - b0
    H = max(BAY_MIN_H, min(12.0, 3.5 + .3 * min(W, D)))
    Ha = max(5.6, min(7.0, .62 * H))

    # ---- minarets: at the hall's front corners, in front of it when the footprint reaches there, else engaged
    n_min = 2 if total_area >= TWO_MINARETS_AREA else 1
    mname = "Mosque_Minaret2" if n_min == 2 else "Mosque_Minaret"
    m2 = MINARET_BASE / 2
    sides = [-1, 1] if n_min == 2 else [(-1 if _hash(key, 1) < .5 else 1)]
    if n_min == 1 and clear:   # one minaret: the front corner farther from the street
        sides = [max((-1, 1), key=lambda sg: clear(*W2(a0, b0 if sg < 0 else b1)))]
    minarets = []
    for sgn in sides:
        bb = (b0 + m2) if sgn < 0 else (b1 - m2)
        out_a = a0 - m2
        corners = [(out_a + da, bb + db) for da in (-m2 + .2, m2 - .2) for db in (-m2 + .2, m2 - .2)]
        aa = out_a if all(inside(lp, *c) and (not okc or okc(*c)) for c in corners) else a0 + m2
        minarets.append((aa, bb))
    mrects = [(aa - m2, aa + m2, bb - m2, bb + m2) for aa, bb in minarets]

    # ---- hall shell, plinth, cornice
    hall_r = (a0, a1, b0, b1)
    put("Mosque_Hall", (a0 + a1) / 2, (b0 + b1) / 2, 0, (1, 0), W, H, D, band=0)
    box(hall_r, H, "hall")

    def wall_sides(r):
        ra0, ra1, rb0, rb1 = r
        # (name, outward (da, db), wall line point fn(t) -> (a, b), t-range)
        return [("front", (-1, 0), lambda t: (ra0, t), (rb0, rb1)),
                ("back", (1, 0), lambda t: (ra1, t), (rb0, rb1)),
                ("left", (0, -1), lambda t: (t, rb0), (ra0, ra1)),
                ("right", (0, 1), lambda t: (t, rb1), (ra0, ra1))]

    def covered(r, side, others):
        ra0, ra1, rb0, rb1 = r
        cuts = []
        for o in others:
            oa0, oa1, ob0, ob1 = o
            if side == "front" and abs(oa1 - ra0) < .3: cuts.append((ob0, ob1))
            if side == "back" and abs(oa0 - ra1) < .3: cuts.append((ob0, ob1))
            if side == "left" and abs(ob1 - rb0) < .3: cuts.append((oa0, oa1))
            if side == "right" and abs(ob0 - rb1) < .3: cuts.append((oa0, oa1))
            # an engaged minaret overlapping the wall line
            if side in ("front", "back"):
                line = ra0 if side == "front" else ra1
                if oa0 < line - .01 and oa1 > line + .01: cuts.append((ob0, ob1))
            else:
                line = rb0 if side == "left" else rb1
                if ob0 < line - .01 and ob1 > line + .01: cuts.append((oa0, oa1))
        return cuts

    def bays(r, h, others, part, oculus=False, skip=None):
        for side, d, at, (t0, t1) in wall_sides(r):
            for s0, s1 in _minus((t0, t1), covered(r, side, others)):
                L = s1 - s0
                n = int((L - .8) // BAY_W)
                if n <= 0:
                    continue
                start = s0 + (L - n * BAY_W) / 2
                for k in range(n):
                    t = start + BAY_W * (k + .5)
                    if skip and skip(side, t):
                        continue
                    a, b = at(t)
                    put(part, a, b, 0, d)
                    if oculus:
                        put("Mosque_Oculus", a, b, h - OCULUS_DROP, d)

    def trims(r, h):
        for side, d, at, (t0, t1) in wall_sides(r):
            a, b = at((t0 + t1) / 2)
            L = t1 - t0 + .3
            put("Mosque_Plinth", a, b, 0, d, sx=L)
            put("Mosque_Cornice", a, b, h, d, sx=L)

    others_h = annex + ([portico] if portico else []) + mrects
    bays(hall_r, H, others_h, "Mosque_WallBay", oculus=H >= OCULUS_MIN_H)
    trims(hall_r, H)

    # ---- annexes (lower blocks: entrance block behind a narrow portico, side rooms, mihrab bay)
    for r in annex:
        ra0, ra1, rb0, rb1 = r
        put("Mosque_Hall", (ra0 + ra1) / 2, (rb0 + rb1) / 2, 0, (1, 0), rb1 - rb0, Ha, ra1 - ra0, band=0)
        box(r, Ha, "annex")
        others = [hall_r] + [o for o in annex if o is not r] + ([portico] if portico else []) + mrects
        if Ha >= LOW_MIN_H:
            bays(r, Ha, others, "Mosque_WallBayLow")
        trims(r, Ha)

    # ---- portico: bays with small domes, columns, end arches; the door behind its middle
    door = None
    if portico:
        pa0, pa1, pb0, pb1 = portico
        # leave the minaret squares out of the arcade
        for ra0_, ra1_, rb0_, rb1_ in mrects:
            if ra1_ > pa0 + .1 and ra0_ < pa1 - .1:
                if rb0_ <= pb0 + .1:
                    pb0 = max(pb0, rb1_)
                elif rb1_ >= pb1 - .1:
                    pb1 = min(pb1, rb0_)
        P = pa1 - pa0
        Wp = pb1 - pb0
        n = max(2, int(round(Wp / 4.2)))
        while n > 2 and Wp / n < 3.0:
            n -= 1
        bw = Wp / n
        behind = any(abs(o[0] - pa1) < .3 and min(o[3], pb1) - max(o[2], pb0) > 1 for o in annex)
        hp = max(5.2, min(7.2, PORTICO_H * bw / PORTICO_W, H - 1.0, (Ha - .3) if behind else 99))
        sx, sy, sz = bw / PORTICO_W, hp / PORTICO_H, P / PORTICO_D
        for i in range(n):
            bc = pb0 + bw * (i + .5)
            put("Mosque_Portico", pa1, bc, 0, (-1, 0), sx, sy, sz)
            rr = .42 * min(bw, P)
            put("Mosque_SmallDome", pa1 - P / 2, bc, PORTICO_TOP * sy, (1, 0), rr, rr, rr)
        for i in range(n + 1):
            put("Mosque_Column", pa1 - PORTICO_COL * sz, pb0 + bw * i, 0, (-1, 0), 1, sy, 1)
        for be in (pb0, pb1):
            put("Mosque_PorticoEnd", pa1, be, 0, (-1, 0), 1, sy, sz)
        put("Mosque_Hall", (pa0 + pa1) / 2, (pb0 + pb1) / 2, 0, (1, 0), pb1 - pb0, PORTICO_TOP * sy, P, band=2)
        box((pa0, pa1, pb0, pb1), PORTICO_TOP * sy, "portico")
        door = (pa1, (pb0 + pb1) / 2)
        # windows on the wall behind the arcade (one tier, the door bay left free)
        nb = int((Wp - .8) // BAY_W)
        start = pb0 + (Wp - nb * BAY_W) / 2
        for k in range(nb):
            t = start + BAY_W * (k + .5)
            if abs(t - door[1]) < (DOOR_W + BAY_W) / 2:
                continue
            put("Mosque_WallBayLow", pa1, t, 0, (-1, 0))
    else:
        door = (a0, (b0 + b1) / 2)
    put("Mosque_Door", door[0], door[1], 0, (-1, 0))

    # ---- domes
    span = min(W, D)
    R = max(3.2, min(10.0, .36 * span))
    hc = ((a0 + a1) / 2, (b0 + b1) / 2)
    put("Mosque_Dome", hc[0], hc[1], H, (1, 0), R, R, R)
    put("Mosque_Dome_Far", hc[0], hc[1], H, (1, 0), R, R, R, band=2)
    put("Mosque_Alem", hc[0], hc[1], H + DOME_TOP * R, (1, 0), *(3 * [max(.7, min(1.4, R / 6))]))
    tr = max(.6, min(1.4, .16 * R))
    if 1.08 * R + tr <= span / 2 + .05:
        for da in (-1, 1):
            for db in (-1, 1):
                put("Mosque_Turret", hc[0] + da * 1.08 * R, hc[1] + db * 1.08 * R, H, (1, 0), tr, tr, tr)
    half = []
    long_a = D >= W
    Lh = (D if long_a else W) / 2
    rh = min(.5 * R, Lh - .92 * R - .4)
    if max(D, W) >= 1.12 * min(D, W) and rh >= max(1.6, .3 * R):   # only a hall clearly longer than wide
        for sgn in (-1, 1):
            d = (sgn, 0) if long_a else (0, sgn)
            pa = hc[0] + d[0] * .92 * R
            pb = hc[1] + d[1] * .92 * R
            put("Mosque_HalfDome", pa, pb, H, d, rh, rh, rh)
            put("Mosque_HalfDome_Far", pa, pb, H, d, rh, rh, rh, band=2)
            half.append(rh)

    # ---- minarets (door of the pedestal faces the entrance side)
    for aa, bb in minarets:
        put(mname, aa, bb, 0, (-1, 0))
        put(mname + "_Far", aa, bb, 0, (-1, 0), band=2)
        boxes.append(dict(kind="minaret", **{k: v for k, v in zip(("x", "z"), [round(c, 3) for c in W2(aa, bb)])},
                          yaw=round(yaw_of(fx, fz), 2), sx=MINARET_BASE, sz=MINARET_BASE, h=MINARET_H[mname]))

    # ---- şadırvan: in front of the entrance, else beside the hall
    sad = None
    if free is not None:
        fa = (portico[0] if portico else a0)
        tries = [(fa - SADIRVAN_R - 3.0, (b0 + b1) / 2), (fa - SADIRVAN_R - 5.0, (b0 + b1) / 2),
                 ((a0 + a1) / 2, b0 - SADIRVAN_R - 3.0), ((a0 + a1) / 2, b1 + SADIRVAN_R + 3.0)]
        for ta, tb in tries:
            x, z = W2(ta, tb)
            if free(x, z, SADIRVAN_R + .5):
                put("Mosque_Sadirvan", ta, tb, 0, (-1, 0))
                sad = (round(x, 2), round(z, 2))
                break

    info = dict(fx=round(fx, 5), fz=round(fz, 5), sx=round(sx_, 5), sz=round(sz_, 5), cx=round(cx, 3), cz=round(cz, 3),
                hall=[round(v, 2) for v in (a0, a1, b0, b1)], hallH=round(H, 2), annexH=round(Ha, 2),
                portico=[round(v, 2) for v in portico] if portico else None, domeR=round(R, 2), halfDomes=half,
                minarets=len(minarets), minaret=mname, sadirvan=sad, area=round(total_area, 1),
                annex=[[round(v, 2) for v in r] for r in annex])
    return dict(parts=parts, boxes=boxes, info=info)
