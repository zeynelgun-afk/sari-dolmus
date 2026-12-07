using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    // ---------- map file (tools/osm-convert.ps1 → Resources/Map/<name>.json), JsonUtility-friendly ----------
    [System.Serializable] public class MapNode { public float x, z; public bool sig, cross; }
    [System.Serializable] public class MapRoad { public string name, kind; public int lanes; public bool oneway; public int[] nodes; }
    [System.Serializable] public class MapPoly { public string kind, name; public int levels; public float[] pts; }
    [System.Serializable] public class MapPoint { public float x, z; public string kind, name; }
    [System.Serializable]
    public class MapData
    {
        public string name, source;
        public float lat0, lon0, half;
        public MapNode[] nodes;
        public MapRoad[] roads;
        public MapPoly[] buildings, areas;
        public float[] trees, lamps;
        public MapPoint[] stops, shops;
        /// <summary>
        /// Polygon maps (tools/osm_convert.py --boundary, e.g. the whole neighbourhood): the boundary ring (x,z flat)
        /// and how far content reaches beyond it (buildings: buffer, roads: buffer + 60 m). Empty = the old square
        /// maps (|x|, |z| ≤ half).
        /// </summary>
        public float buffer;
        public float[] boundary;
        /// <summary>Optional x,z: the bus starts on the start road nearest to this point (default: the origin).</summary>
        public float[] start;
        public Vector2 StartNear => start != null && start.Length >= 2 ? new Vector2(start[0], start[1]) : Vector2.zero;

        public static MapData Load(string name)
        {
            var ta = Resources.Load<TextAsset>("Map/" + name);
            var m = ta != null ? JsonUtility.FromJson<MapData>(ta.text) : null;
            m?.Prepare();
            m?.ConnectDeadEnds(40f);
            return m;
        }

        // ---------- the playable region: a square (old maps) or the boundary polygon + buffer ----------
        [System.NonSerialized] public Vector2[] Ring;
        [System.NonSerialized] public Vector2 Min, Max;   // region bounds (polygon + buffer, or the square)
        public bool IsPolygon => Ring != null && Ring.Length >= 3;
        public Vector2 Centre => (Min + Max) / 2;
        /// <summary>Half of the larger side of the region's bounds (big map, ground, probe).</summary>
        public float Extent => Mathf.Max(Max.x - Min.x, Max.y - Min.y) / 2;

        public void Prepare()
        {
            if (boundary != null && boundary.Length >= 6)
            {
                Ring = Poly(boundary);
                Min = Ring[0]; Max = Ring[0];
                foreach (var q in Ring) { Min = Vector2.Min(Min, q); Max = Vector2.Max(Max, q); }
                Min -= Vector2.one * buffer; Max += Vector2.one * buffer;
            }
            else { Ring = null; Min = -Vector2.one * half; Max = Vector2.one * half; }
        }

        /// <summary>Distance from p to the boundary ring, negative inside (polygon maps only).</summary>
        public float RingDist(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = Ring.Length - 1; i < Ring.Length; j = i++)
            {
                var a = Ring[j]; var d = Ring[i] - a; float l2 = d.sqrMagnitude;
                var q = l2 < 1e-6f ? a : a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / l2);
                best = Mathf.Min(best, (p - q).sqrMagnitude);
            }
            best = Mathf.Sqrt(best);
            return RoadNet.Inside(Ring, p) ? -best : best;
        }

        /// <summary>
        /// Inside the playable region grown by `margin` metres (negative: shrunk). Square maps: |x|, |z| ≤ half +
        /// margin. Polygon maps: within buffer + margin of the boundary polygon (or inside it).
        /// </summary>
        public bool InPlay(Vector2 p, float margin)
        {
            if (!IsPolygon) return Mathf.Abs(p.x) <= half + margin && Mathf.Abs(p.y) <= half + margin;
            float reach = buffer + margin;
            if (p.x < Min.x - margin - 1 || p.x > Max.x + margin + 1 || p.y < Min.y - margin - 1 || p.y > Max.y + margin + 1) return false;
            return RingDist(p) <= reach;
        }

        /// <summary>Tests: dead ends joined to a nearby road.</summary>
        [System.NonSerialized] public int DeadEndsJoined;

        /// <summary>
        /// Roads that stop in the middle of the map (7 in Huzurevleri, each 5–32 m from another road: the extract cut
        /// them or OSM has them unfinished) looked chopped off (Zeynel, 2026-11-29). Join each to the nearest point of
        /// another road with a short street, unless the gap is longer than maxGap or the link would cross a building.
        /// Map-edge ends stay as they are.
        /// </summary>
        public void ConnectDeadEnds(float maxGap)
        {
            if (nodes == null || roads == null) return;
            var nodeList = new List<MapNode>(nodes);
            var roadList = new List<MapRoad>(roads);
            var uses = new int[nodes.Length];
            foreach (var r in roads)
                for (int i = 0; i < r.nodes.Length; i++) uses[r.nodes[i]] += (i == 0 || i == r.nodes.Length - 1) ? 2 : 1;
            var polys = new List<Vector2[]>();
            if (buildings != null) foreach (var b in buildings) if (b.pts != null && b.pts.Length >= 6) polys.Add(Poly(b.pts));
            bool Blocked(Vector2 a, Vector2 b)
            {
                float L = (b - a).magnitude; var d = (b - a) / Mathf.Max(L, 1e-4f); var nrm = new Vector2(-d.y, d.x);
                for (float t = 1.5f; t < L - 1f; t += 1f)
                    for (int k = -1; k <= 1; k++)
                    {
                        var q = a + d * t + nrm * (k * 2.5f);
                        foreach (var p in polys) if (RoadNet.Inside(p, q)) return true;
                    }
                return false;
            }
            for (int ri = 0; ri < roads.Length; ri++)
            {
                var r = roads[ri];
                foreach (int k in new[] { r.nodes[0], r.nodes[r.nodes.Length - 1] })
                {
                    if (uses[k] != 2) continue;                                   // shared or already a junction
                    var e = new Vector2(nodes[k].x, nodes[k].z);
                    if (!InPlay(e, -5)) continue;   // the map's edge
                    int bestRoad = -1, bestSeg = -1; float bestD = maxGap; Vector2 bestQ = default; float bestT = 0;
                    for (int rj = 0; rj < roadList.Count; rj++)
                    {
                        if (rj == ri) continue;
                        var rr = roadList[rj];
                        for (int i = 0; i + 1 < rr.nodes.Length; i++)
                        {
                            var a = new Vector2(nodeList[rr.nodes[i]].x, nodeList[rr.nodes[i]].z);
                            var b = new Vector2(nodeList[rr.nodes[i + 1]].x, nodeList[rr.nodes[i + 1]].z);
                            var ab = b - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue;
                            float t = Mathf.Clamp01(Vector2.Dot(e - a, ab) / l2);
                            var q = a + ab * t; float d = (q - e).magnitude;
                            if (d < bestD && d > .5f) { bestD = d; bestRoad = rj; bestSeg = i; bestQ = q; bestT = t * Mathf.Sqrt(l2); }
                        }
                    }
                    if (bestRoad < 0 || Blocked(e, bestQ)) continue;
                    var tr = roadList[bestRoad];
                    float segLen = (new Vector2(nodeList[tr.nodes[bestSeg + 1]].x, nodeList[tr.nodes[bestSeg + 1]].z) - new Vector2(nodeList[tr.nodes[bestSeg]].x, nodeList[tr.nodes[bestSeg]].z)).magnitude;
                    int qi;
                    if (bestT < 2f) qi = tr.nodes[bestSeg];                         // close to a vertex: use it
                    else if (segLen - bestT < 2f) qi = tr.nodes[bestSeg + 1];
                    else
                    {   // split the target road at the joint
                        qi = nodeList.Count; nodeList.Add(new MapNode { x = bestQ.x, z = bestQ.y });
                        var nl = new List<int>(tr.nodes); nl.Insert(bestSeg + 1, qi); tr.nodes = nl.ToArray();
                    }
                    roadList.Add(new MapRoad { name = "", kind = r.kind, lanes = 2, oneway = false, nodes = new[] { k, qi } });
                    uses[k] += 2;
                    DeadEndsJoined++;
                }
            }
            nodes = nodeList.ToArray(); roads = roadList.ToArray();
        }

        public static Vector2[] Poly(float[] pts)
        {
            var p = new Vector2[pts.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(pts[2 * i], pts[2 * i + 1]);
            return p;
        }
    }

    /// <summary>
    /// Polygons (building footprints) bucketed on a 32 m grid by their bounds: "is p inside / near a building"
    /// asks only the few footprints around p (the whole-neighbourhood map has 1200 of them; every tree, lamp,
    /// parking strip and sidewalk sample used to test them all).
    /// </summary>
    public class PolyGrid
    {
        const float Cell = 32f;
        public readonly List<Vector2[]> Polys = new List<Vector2[]>();
        public readonly List<Rect> Bounds = new List<Rect>();
        readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        public void Add(Vector2[] poly)
        {
            Vector2 mn = poly[0], mx = poly[0];
            foreach (var q in poly) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
            int id = Polys.Count; Polys.Add(poly); Bounds.Add(Rect.MinMaxRect(mn.x, mn.y, mx.x, mx.y));
            for (int cx = Mathf.FloorToInt(mn.x / Cell); cx <= Mathf.FloorToInt(mx.x / Cell); cx++)
                for (int cz = Mathf.FloorToInt(mn.y / Cell); cz <= Mathf.FloorToInt(mx.y / Cell); cz++)
                {
                    if (!cells.TryGetValue(Key(cx, cz), out var l)) cells[Key(cx, cz)] = l = new List<int>();
                    l.Add(id);
                }
        }

        readonly List<int> hits = new List<int>();
        int stamp; int[] seen = new int[0];
        /// <summary>Indices of polygons whose bounds come within pad of p (each once).</summary>
        public List<int> Near(Vector2 p, float pad)
        {
            hits.Clear();
            if (seen.Length < Polys.Count) seen = new int[Polys.Count * 2];
            stamp++;
            for (int cx = Mathf.FloorToInt((p.x - pad) / Cell); cx <= Mathf.FloorToInt((p.x + pad) / Cell); cx++)
                for (int cz = Mathf.FloorToInt((p.y - pad) / Cell); cz <= Mathf.FloorToInt((p.y + pad) / Cell); cz++)
                    if (cells.TryGetValue(Key(cx, cz), out var l))
                        foreach (int i in l)
                        {
                            if (seen[i] == stamp) continue;
                            seen[i] = stamp;
                            var b = Bounds[i];
                            if (p.x < b.xMin - pad || p.x > b.xMax + pad || p.y < b.yMin - pad || p.y > b.yMax + pad) continue;
                            hits.Add(i);
                        }
            return hits;
        }

        public bool Inside(Vector2 p)
        {
            foreach (int i in Near(p, 0)) if (RoadNet.Inside(Polys[i], p)) return true;
            return false;
        }

        /// <summary>Inside a polygon or within pad of one of its edges.</summary>
        public bool InsidePad(Vector2 p, float pad)
        {
            foreach (int i in Near(p, pad))
            {
                var poly = Polys[i];
                if (RoadNet.Inside(poly, p)) return true;
                for (int k = 0, j = poly.Length - 1; k < poly.Length; j = k++)
                {
                    var a = poly[j]; var d = poly[k] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue;
                    var q = a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / l2);
                    if ((p - q).sqrMagnitude < pad * pad) return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Road graph of a real (OpenStreetMap) map: junction/end nodes and edges with polylines (docs/HARITA_OSM.md).
    /// Edges carry width and lane counts (forward = a→b). Driving is on the right: a lane's centre is offset to
    /// the right of its travel direction. Junction radius = how far edge geometry is trimmed back from a node so
    /// the junction can be filled separately.
    /// </summary>
    public class RoadNet
    {
        public const float LaneW = 3.2f, ParkW = 2.2f;

        public class Node
        {
            public int id; public Vector2 p; public bool signal, crossing, boundary;
            public float radius;
            public readonly List<int> edges = new List<int>();
        }

        public class Edge
        {
            public int id, a, b;
            public Vector2[] pts; public float[] cum; public float len;
            public float width; public int lanesF, lanesB; public bool oneway;
            /// <summary>Parking strip width along each kerb (0 = none); the traffic lanes stay in the middle.</summary>
            public float parking;
            /// <summary>Where a vehicle halting at the kerb puts its centre (lateral offset, right of its direction).</summary>
            public float KerbStop => parking > 0 ? width / 2 - 1.25f : width / 2 - LaneW / 2 - .3f;
            /// <summary>Centre of the kerb-side traffic lane (right of the direction), inside any parking strip.</summary>
            public float DriveLane => width / 2 - parking - LaneW / 2 - .3f;
            public string name, kind;
            /// <summary>Crossings in the middle of the edge (distance along it).</summary>
            public readonly List<float> crossings = new List<float>();
            /// <summary>Traffic lights on interior nodes (distance along the edge from a); OSM tags them on the approach.</summary>
            public readonly List<float> signals = new List<float>();
            public int Other(int node) => node == a ? b : a;
            public bool Major => kind == "secondary" || kind == "primary" || kind == "tertiary" || kind == "trunk";
        }

        public readonly List<Node> Nodes = new List<Node>();
        public readonly List<Edge> Edges = new List<Edge>();
        public float Half;
        public MapData Map;

        public static RoadNet Current;

        public static RoadNet Build(MapData m)
        {
            var net = new RoadNet { Half = m.half, Map = m };
            var uses = new int[m.nodes.Length];
            foreach (var r in m.roads)
                for (int i = 0; i < r.nodes.Length; i++) uses[r.nodes[i]] += (i == 0 || i == r.nodes.Length - 1) ? 2 : 1;
            var nodeOf = new Dictionary<int, int>();
            int NodeFor(int k)
            {
                if (nodeOf.TryGetValue(k, out var id)) return id;
                var mn = m.nodes[k];
                var n = new Node { id = net.Nodes.Count, p = new Vector2(mn.x, mn.z), signal = mn.sig, crossing = mn.cross };
                n.boundary = !m.InPlay(n.p, 20);
                net.Nodes.Add(n); nodeOf[k] = n.id; return n.id;
            }
            foreach (var r in m.roads)
            {
                int start = 0;
                for (int i = 1; i < r.nodes.Length; i++)
                {
                    if (uses[r.nodes[i]] < 2 && i < r.nodes.Length - 1) continue;
                    var pts = new Vector2[i - start + 1];
                    for (int k = start; k <= i; k++) pts[k - start] = new Vector2(m.nodes[r.nodes[k]].x, m.nodes[r.nodes[k]].z);
                    var e = new Edge { id = net.Edges.Count, a = NodeFor(r.nodes[start]), b = NodeFor(r.nodes[i]), pts = pts, name = r.name, kind = r.kind, oneway = r.oneway };
                    int lanes = r.lanes > 0 ? r.lanes : 2;
                    if (e.oneway) { e.lanesF = lanes; e.lanesB = 0; }
                    else { e.lanesF = Mathf.Max(1, lanes / 2); e.lanesB = Mathf.Max(1, lanes - e.lanesF); }
                    e.width = (e.lanesF + e.lanesB) * LaneW + .6f;
                    // two-way residential streets: a parking strip along each kerb (Huzurevleri's side streets are
                    // lined with parked cars; centreline-to-building clearance there is 14 m median, 9 m at the 10 %)
                    if (!e.oneway && (e.kind == "residential" || e.kind == "unclassified" || e.kind == "living_street"))
                    { e.parking = ParkW; e.width += 2 * ParkW; }
                    e.cum = new float[pts.Length];
                    for (int k = 1; k < pts.Length; k++) e.cum[k] = e.cum[k - 1] + (pts[k] - pts[k - 1]).magnitude;
                    e.len = e.cum[pts.Length - 1];
                    // crossings tagged on interior nodes of this stretch
                    for (int k = start + 1; k < i; k++)
                    {
                        if (m.nodes[r.nodes[k]].cross) e.crossings.Add(e.cum[k - start]);
                        if (m.nodes[r.nodes[k]].sig) e.signals.Add(e.cum[k - start]);
                    }
                    if (e.len > .5f && e.a != e.b) { net.Edges.Add(e); net.Nodes[e.a].edges.Add(e.id); net.Nodes[e.b].edges.Add(e.id); }
                    start = i;
                }
            }
            net.BuildGrid();
            if (m.buildings != null) net.FitToBuildings(m.buildings);   // before the junction radii (they use the widths)
            foreach (var n in net.Nodes)
            {
                if (n.edges.Count < 3) { n.radius = 0; continue; }
                float w = 0; foreach (var ei in n.edges) w = Mathf.Max(w, net.Edges[ei].width);
                n.radius = w / 2 + 2.5f;
            }
            return net;
        }

        // ---------- roads vs buildings (2026-11-29: "yolun ortasında bina var") ----------
        /// <summary>Side streets whose parking strips ran into buildings (tests).</summary>
        public int ParkingDropped;

        /// <summary>Half width of the traffic lanes alone (no parking strips).</summary>
        public static float LanesHalf(Edge e) => (e.lanesF + e.lanesB) * LaneW / 2 + .3f;

        static void Bounds(Vector2[] poly, out Vector2 mn, out Vector2 mx)
        {
            mn = poly[0]; mx = poly[0];
            foreach (var q in poly) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
        }

        static void Bounds(Edge e, float pad, out Vector2 mn, out Vector2 mx)
        {
            Bounds(e.pts, out mn, out mx);
            mn -= Vector2.one * pad; mx += Vector2.one * pad;
        }

        /// <summary>
        /// The generic widths (2.2 m parking strip each side of two-way side streets) are wider than many real
        /// Huzurevleri streets: where a strip runs into a building, that street gets no parking strip (narrower road,
        /// no cars parked inside walls).
        /// </summary>
        void FitToBuildings(MapPoly[] buildings)
        {
            var grid = new PolyGrid();
            foreach (var b in buildings)
            {
                if (b.pts == null || b.pts.Length < 6) continue;
                grid.Add(MapData.Poly(b.pts));
            }
            foreach (var e in Edges)
            {
                if (e.parking <= 0) continue;
                float inner = LanesHalf(e) + .4f, outer = e.width / 2 - .2f;
                bool hit = false;
                for (float s = 0; s <= e.len && !hit; s += 2f)
                {
                    var c = PointAt(e, s, out var t); var r = Right(t);
                    for (int side = -1; side <= 1 && !hit; side += 2)
                        for (float off = inner; off <= outer + .01f && !hit; off += .9f)
                            if (grid.Inside(c + r * side * off)) hit = true;
                }
                if (hit) { e.parking = 0; e.width -= 2 * ParkW; ParkingDropped++; }
            }
        }

        /// <summary>
        /// True when a building footprint reaches more than `margin` metres into some road's traffic lanes (OSM puts
        /// e.g. a metro station box right across Alparslan Türkeş Bulvarı): such buildings are left out, the road wins.
        /// </summary>
        public bool BlocksLanes(Vector2[] poly, float margin = 1f)
        {
            Bounds(poly, out var mn, out var mx);
            foreach (var e in Edges)
            {
                Bounds(e, e.width, out var emn, out var emx);
                if (mx.x < emn.x || mn.x > emx.x || mx.y < emn.y || mn.y > emx.y) continue;
                float hl = Mathf.Max(0, LanesHalf(e) - margin);
                for (float s = 0; s <= e.len; s += 1f)
                {
                    var c = PointAt(e, s, out var t); var r = Right(t);
                    for (float off = -hl; off <= hl + .01f; off += Mathf.Max(.5f, hl / 3f))
                    {
                        var q = c + r * off;
                        if (q.x >= mn.x && q.x <= mx.x && q.y >= mn.y && q.y <= mx.y && Inside(poly, q)) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Point and unit tangent (a→b) at distance s along the edge.</summary>
        public static Vector2 PointAt(Edge e, float s, out Vector2 tangent)
        {
            s = Mathf.Clamp(s, 0, e.len);
            int k = 1;
            while (k < e.pts.Length - 1 && e.cum[k] < s) k++;
            var d = e.pts[k] - e.pts[k - 1]; float l = e.cum[k] - e.cum[k - 1];
            tangent = l > 1e-4f ? d / l : Vector2.up;
            return e.pts[k - 1] + tangent * (s - e.cum[k - 1]);
        }

        /// <summary>Right-hand normal of a travel direction (x east, z north): (t.y, -t.x).</summary>
        public static Vector2 Right(Vector2 t) => new Vector2(t.y, -t.x);

        // ---------- segment grid (the whole-neighbourhood map has ~2000 edges; Nearest ran over all of them) ----------
        const float GridCell = 40f;
        readonly Dictionary<long, List<int>> segGrid = new Dictionary<long, List<int>>();   // cell → edge * 4096 + segment
        static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        void BuildGrid()
        {
            segGrid.Clear();
            foreach (var e in Edges)
                for (int k = 1; k < e.pts.Length; k++)
                {
                    Vector2 a = e.pts[k - 1], b = e.pts[k];
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / GridCell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / GridCell);
                    int z0 = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / GridCell), z1 = Mathf.FloorToInt(Mathf.Max(a.y, b.y) / GridCell);
                    for (int cx = x0; cx <= x1; cx++)
                        for (int cz = z0; cz <= z1; cz++)
                        {
                            if (!segGrid.TryGetValue(Key(cx, cz), out var l)) segGrid[Key(cx, cz)] = l = new List<int>();
                            l.Add(e.id * 4096 + k);
                        }
                }
        }

        /// <summary>Nearest edge to p: distance along it, signed lateral offset (+ right of a→b), absolute distance.</summary>
        public Edge Nearest(Vector2 p, out float s, out float lateral)
        {
            Edge best = null; float bd = float.MaxValue; s = 0; lateral = 0;
            int pcx = Mathf.FloorToInt(p.x / GridCell), pcz = Mathf.FloorToInt(p.y / GridCell);
            // rings of grid cells; stop once the ring is farther than the best hit (or the whole grid was searched)
            for (int ring = 0; ring < 200; ring++)
            {
                if (best != null && (ring - 1) * GridCell > Mathf.Sqrt(bd)) break;
                bool any = false;
                for (int cx = pcx - ring; cx <= pcx + ring; cx++)
                    for (int cz = pcz - ring; cz <= pcz + ring; cz++)
                    {
                        if (Mathf.Max(Mathf.Abs(cx - pcx), Mathf.Abs(cz - pcz)) != ring) continue;
                        if (!segGrid.TryGetValue(Key(cx, cz), out var l)) continue;
                        any = true;
                        foreach (int code in l)
                        {
                            var e = Edges[code / 4096]; int k = code % 4096;
                            var a = e.pts[k - 1]; var d = e.pts[k] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue;
                            float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / l2);
                            var q = a + d * t; float dist = (p - q).sqrMagnitude;
                            if (dist < bd || (dist == bd && best != null && e.id < best.id))
                            {
                                bd = dist; best = e; s = e.cum[k - 1] + Mathf.Sqrt(l2) * t;
                                lateral = Vector2.Dot(p - q, Right(d.normalized));
                            }
                        }
                    }
                if (!any && best == null && ring * GridCell > 4000) break;
            }
            return best;
        }

        /// <summary>Edges with a segment within r of p (grid query; may repeat an edge).</summary>
        public void EdgesNear(Vector2 p, float r, List<int> into)
        {
            into.Clear();
            int x0 = Mathf.FloorToInt((p.x - r) / GridCell), x1 = Mathf.FloorToInt((p.x + r) / GridCell);
            int z0 = Mathf.FloorToInt((p.y - r) / GridCell), z1 = Mathf.FloorToInt((p.y + r) / GridCell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                    if (segGrid.TryGetValue(Key(cx, cz), out var l))
                        foreach (int code in l) { int ei = code / 4096; if (into.Count == 0 || into[into.Count - 1] != ei) into.Add(ei); }
        }

        // ---------- navigation (Hud / MapRoute) ----------
        float[] navDist; int[] navEdge; bool[] navDone;
        readonly List<int> navChain = new List<int>();
        const float UTurnCost = 120f;   // turning round in the street: only when it is really shorter

        /// <summary>
        /// Shortest drivable route from `from` (driving along `fwd`) to `to`, as a polyline on the road centrelines.
        /// Dijkstra over the junction graph (≈ 250 nodes); one-way edges only a→b; starting against the current
        /// heading costs a U-turn penalty. Returns false when either point has no road.
        /// </summary>
        public bool Route(Vector2 from, Vector2 fwd, Vector2 to, List<Vector2> pts, out float length)
        {
            pts.Clear(); length = 0;
            var e0 = Nearest(from, out float s0, out _); var e1 = Nearest(to, out float s1, out _);
            if (e0 == null || e1 == null) return false;
            PointAt(e0, s0, out var t0);
            bool alongAB = Vector2.Dot(t0, fwd) >= 0;
            float best = float.MaxValue;
            if (e0 == e1 && (alongAB ? s1 >= s0 : s1 <= s0) && (!e0.oneway || s1 >= s0))
            {   // the stop is ahead on this very street
                best = Mathf.Abs(s1 - s0);
                AppendAlong(e0, s0, s1, pts);
                length = best; return true;
            }
            int n = Nodes.Count;
            if (navDist == null || navDist.Length != n) { navDist = new float[n]; navEdge = new int[n]; navDone = new bool[n]; }
            for (int i = 0; i < n; i++) { navDist[i] = float.MaxValue; navEdge[i] = -1; navDone[i] = false; }
            // leave the current street towards b (a→b, always allowed) or towards a (only two-way)
            navDist[e0.b] = e0.len - s0 + (alongAB ? 0 : UTurnCost);
            if (!e0.oneway) navDist[e0.a] = Mathf.Min(navDist[e0.a], s0 + (alongAB ? UTurnCost : 0));
            Dijkstra(null);
            // reach the stop's street from a (driving a→b) or from b (two-way only)
            float viaA = navDist[e1.a] < float.MaxValue ? navDist[e1.a] + s1 : float.MaxValue;
            float viaB = !e1.oneway && navDist[e1.b] < float.MaxValue ? navDist[e1.b] + e1.len - s1 : float.MaxValue;
            int end = viaA <= viaB ? e1.a : e1.b;
            best = Mathf.Min(viaA, viaB);
            if (best == float.MaxValue) return false;
            // walk back to the first node
            var chain = navChain; chain.Clear();   // edges, last to first
            int node = end;
            while (navEdge[node] >= 0) { chain.Add(navEdge[node]); node = Edges[navEdge[node]].Other(node); }
            // node is now the node we left the start street through
            AppendAlong(e0, s0, node == e0.b ? e0.len : 0, pts);
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                var e = Edges[chain[i]];
                bool ab = e.a == node;
                AppendAlong(e, ab ? 0 : e.len, ab ? e.len : 0, pts);
                node = e.Other(node);
            }
            AppendAlong(e1, end == e1.a ? 0 : e1.len, s1, pts);
            length = best;
            return true;
        }

        // binary heap of (distance, node) for Dijkstra (~2000 nodes on the whole-neighbourhood map: the linear
        // minimum search cost ~4 M steps per route, twice a second)
        readonly List<(float d, int n)> heap = new List<(float, int)>();
        void HeapPush(float d, int n)
        {
            heap.Add((d, n)); int i = heap.Count - 1;
            while (i > 0) { int p = (i - 1) / 2; if (heap[p].d <= heap[i].d) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; }
        }
        (float d, int n) HeapPop()
        {
            var top = heap[0]; int last = heap.Count - 1; heap[0] = heap[last]; heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < heap.Count && heap[l].d < heap[m].d) m = l;
                if (r < heap.Count && heap[r].d < heap[m].d) m = r;
                if (m == i) break;
                (heap[m], heap[i]) = (heap[i], heap[m]); i = m;
            }
            return top;
        }

        /// <summary>Dijkstra from the seeded navDist; edge cost = length × weight(edge) (null: 1).</summary>
        void Dijkstra(System.Func<Edge, float> weight, bool oneway = true)
        {
            heap.Clear();
            for (int i = 0; i < navDist.Length; i++) if (navDist[i] < float.MaxValue) HeapPush(navDist[i], i);
            while (heap.Count > 0)
            {
                var (du, u) = HeapPop();
                if (navDone[u] || du > navDist[u]) continue;
                navDone[u] = true;
                foreach (int ei in Nodes[u].edges)
                {
                    var e = Edges[ei];
                    if (oneway && e.oneway && e.a != u) continue;
                    int v = e.Other(u);
                    float dv = du + e.len * (weight != null ? weight(e) : 1f);
                    if (dv < navDist[v]) { navDist[v] = dv; navEdge[v] = ei; HeapPush(dv, v); }
                }
            }
        }

        /// <summary>
        /// A dolmuş line through waypoints, preferring the main roads (side streets cost `sideCost` × their length).
        /// Directions are ignored (one polyline for both ways; a divided road's two carriageways are a few metres
        /// apart). Fills pts; false if a leg has no route.
        /// </summary>
        public bool LineRoute(IList<Vector2> waypoints, float sideCost, List<Vector2> pts)
        {
            pts.Clear();
            int n = Nodes.Count;
            if (navDist == null || navDist.Length != n) { navDist = new float[n]; navEdge = new int[n]; navDone = new bool[n]; }
            int start = -1;
            for (int w = 0; w + 1 < waypoints.Count; w++)
            {
                int from = start >= 0 ? start : NearestNode(waypoints[w]), to = NearestNode(waypoints[w + 1]);
                for (int i = 0; i < n; i++) { navDist[i] = float.MaxValue; navEdge[i] = -1; navDone[i] = false; }
                navDist[from] = 0;
                Dijkstra(e => e.Major ? 1f : sideCost, false);
                if (navDist[to] == float.MaxValue) return false;
                var chain = navChain; chain.Clear();
                for (int node = to; navEdge[node] >= 0; node = Edges[navEdge[node]].Other(node)) chain.Add(navEdge[node]);
                int at = from;
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    var e = Edges[chain[i]]; bool ab = e.a == at;
                    AppendAlong(e, ab ? 0 : e.len, ab ? e.len : 0, pts);
                    at = e.Other(at);
                }
                start = to;
            }
            return pts.Count >= 2;
        }

        int NearestNode(Vector2 p)
        {
            var e = Nearest(p, out float s, out _);
            if (e == null) return 0;
            return s < e.len / 2 ? e.a : e.b;
        }

        /// <summary>Polyline of edge e from distance sa to sb (either order), appended to pts without repeating the joint.</summary>
        static void AppendAlong(Edge e, float sa, float sb, List<Vector2> pts)
        {
            void Add(Vector2 p) { if (pts.Count == 0 || (pts[pts.Count - 1] - p).sqrMagnitude > .01f) pts.Add(p); }
            Add(PointAt(e, sa, out _));
            if (sb >= sa) { for (int k = 1; k < e.pts.Length - 1; k++) if (e.cum[k] > sa && e.cum[k] < sb) Add(e.pts[k]); }
            else { for (int k = e.pts.Length - 2; k >= 1; k--) if (e.cum[k] < sa && e.cum[k] > sb) Add(e.pts[k]); }
            Add(PointAt(e, sb, out _));
        }

        /// <summary>Point-in-polygon (even-odd).</summary>
        public static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }

        public static float SignedArea(Vector2[] poly)
        {
            float a = 0;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++) a += (poly[j].x * poly[i].y - poly[i].x * poly[j].y);
            return a / 2;
        }

        /// <summary>Ear-clipping triangulation of a simple polygon (any winding); returns index triples (CCW).</summary>
        public static List<int> Triangulate(Vector2[] poly)
        {
            var tris = new List<int>();
            int n = poly.Length; if (n < 3) return tris;
            var idx = new List<int>(n);
            bool ccw = SignedArea(poly) > 0;
            for (int i = 0; i < n; i++) idx.Add(ccw ? i : n - 1 - i);
            int guard = 0;
            while (idx.Count > 3 && guard++ < 5000)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
                    Vector2 a = poly[i0], b = poly[i1], c = poly[i2];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross <= 1e-6f) continue;   // reflex
                    bool any = false;
                    for (int k = 0; k < idx.Count && !any; k++)
                    {
                        int j = idx[k]; if (j == i0 || j == i1 || j == i2) continue;
                        if (InTri(poly[j], a, b, c)) any = true;
                    }
                    if (any) continue;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    idx.RemoveAt(i); cut = true; break;
                }
                if (!cut) break;   // degenerate: give up on the rest
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return tris;
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }
}
