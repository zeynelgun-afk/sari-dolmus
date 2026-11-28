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

        public static MapData Load(string name)
        {
            var ta = Resources.Load<TextAsset>("Map/" + name);
            return ta != null ? JsonUtility.FromJson<MapData>(ta.text) : null;
        }

        public static Vector2[] Poly(float[] pts)
        {
            var p = new Vector2[pts.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(pts[2 * i], pts[2 * i + 1]);
            return p;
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

        public static RoadNet Current;

        public static RoadNet Build(MapData m)
        {
            var net = new RoadNet { Half = m.half };
            var uses = new int[m.nodes.Length];
            foreach (var r in m.roads)
                for (int i = 0; i < r.nodes.Length; i++) uses[r.nodes[i]] += (i == 0 || i == r.nodes.Length - 1) ? 2 : 1;
            var nodeOf = new Dictionary<int, int>();
            int NodeFor(int k)
            {
                if (nodeOf.TryGetValue(k, out var id)) return id;
                var mn = m.nodes[k];
                var n = new Node { id = net.Nodes.Count, p = new Vector2(mn.x, mn.z), signal = mn.sig, crossing = mn.cross };
                n.boundary = Mathf.Abs(mn.x) > m.half + 20 || Mathf.Abs(mn.z) > m.half + 20;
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
            foreach (var n in net.Nodes)
            {
                if (n.edges.Count < 3) { n.radius = 0; continue; }
                float w = 0; foreach (var ei in n.edges) w = Mathf.Max(w, net.Edges[ei].width);
                n.radius = w / 2 + 2.5f;
            }
            return net;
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

        /// <summary>Nearest edge to p: distance along it, signed lateral offset (+ right of a→b), absolute distance.</summary>
        public Edge Nearest(Vector2 p, out float s, out float lateral)
        {
            Edge best = null; float bd = float.MaxValue; s = 0; lateral = 0;
            foreach (var e in Edges)
                for (int k = 1; k < e.pts.Length; k++)
                {
                    var a = e.pts[k - 1]; var d = e.pts[k] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / l2);
                    var q = a + d * t; float dist = (p - q).sqrMagnitude;
                    if (dist < bd)
                    {
                        bd = dist; best = e; s = e.cum[k - 1] + Mathf.Sqrt(l2) * t;
                        lateral = Vector2.Dot(p - q, Right(d.normalized));
                    }
                }
            return best;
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
