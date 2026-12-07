using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Traffic on the real map's road graph (RoadNet, docs/HARITA_OSM.md):
    /// - cars drive in lanes on the right of their direction; one-way streets only forwards
    /// - at a node they pick a random allowed exit (no U-turn unless it is a dead end) along a quadratic turn curve
    /// - a car leaving the map at a boundary node comes back in from another boundary entry
    /// - IDM car following against cars ahead (world-space cone), the dolmuş and crossing pedestrians
    /// - signals from OpenStreetMap's traffic_signals nodes: nodes within 45 m form one junction group; two phases by
    ///   approach heading (along / across the group's main road); a head on the kerb before each signal node
    /// Choices use MatLib.Hash and UnityEngine.Random, not Rng.
    /// </summary>
    public partial class Traffic
    {
        class OsmSignal
        {
            public Vector2 p; public Vector2 axis; public float offset, bestRank;
            public readonly List<(Material[] lamps, Vector2 approach)> heads = new List<(Material[], Vector2)>();
            public int[] shown;
        }
        readonly List<OsmSignal> osmSignals = new List<OsmSignal>();
        /// <summary>Stop lines per (edge, travel dir): distance from the entry end, its group, world point, travel tangent.</summary>
        readonly Dictionary<(int, int), List<(float ts, OsmSignal g, Vector2 p, Vector2 t)>> stopLines = new Dictionary<(int, int), List<(float, OsmSignal, Vector2, Vector2)>>();
        readonly List<(int edge, int dir)> entries = new List<(int, int)>();
        RoadNet net;
        int osmRedCooldown;
        public int OsmRespawns;   // tests
        public string OsmStats()
        {
            int heads = 0; foreach (var g in osmSignals) heads += g.heads.Count;
            int turning = 0; float maxOff = 0;
            foreach (var c in Cars)
            {
                if (c.turning) { turning++; continue; }
                var e = net.Edges[c.edge];
                var p = RoadNet.PointAt(e, c.dir > 0 ? c.s : e.len - c.s, out _);
                maxOff = Mathf.Max(maxOff, (new Vector2(c.x, c.z) - p).magnitude - e.width / 2);
            }
            return $"cars={Cars.Count} turning={turning} respawns={OsmRespawns} left-turn yields={LeftYields} signalling={SignallingCars} signal groups={osmSignals.Count} heads={heads} entries={entries.Count} worst car beyond road edge={maxOff:F2} m (expect < 0)";
        }

        void BuildOsm()
        {
            net = RoadNet.Current;
            if (net == null) return;
            BuildOsmSignals();
            // boundary entries: edges that start at a map-edge node and lead inwards
            foreach (var e in net.Edges)
            {
                if (net.Nodes[e.a].boundary && e.lanesF > 0) entries.Add((e.id, 1));
                if (net.Nodes[e.b].boundary && e.lanesB > 0) entries.Add((e.id, -1));
            }
            var prefab = Resources.Load<GameObject>("Models/Car");
            var vanPrefab = Resources.Load<GameObject>("Models/Van");
            var pickupPrefab = Resources.Load<GameObject>("Models/Pickup");
            // 38 cars on the original 600 m extract; grows with the map's side (not its area) to keep the CPU cost modest.
            // The whole neighbourhood keeps the 1 km map's 63 cars, in a bubble around the dolmuş (RelocateFar).
            edgeMid = new Vector2[net.Edges.Count];
            for (int i = 0; i < net.Edges.Count; i++) edgeMid[i] = RoadNet.PointAt(net.Edges[i], net.Edges[i].len / 2, out _);
            var bus0 = new Vector2(bus.X, bus.Z);
            var pool = new List<RoadNet.Edge>();
            foreach (var e in net.Edges) if (!Game.OsmBig || (edgeMid[e.id] - bus0).magnitude < BubbleR - 60) pool.Add(e);
            if (pool.Count == 0) pool.AddRange(net.Edges);
            int n = Mathf.RoundToInt(38 * Mathf.Clamp((Game.OsmBig ? 500f : net.Half) / 300f, 1f, 2f)), tries = 0;
            for (int k = 0; Cars.Count < n && tries < n * 10; k++, tries++)
            {
                float h0 = MatLib.Hash(k, 1, 9090), h1 = MatLib.Hash(k, 2, 9090), h2 = MatLib.Hash(k, 3, 9090);
                var e = pool[(int)(h0 * pool.Count) % pool.Count];
                int dir = e.oneway ? 1 : (h1 < .5f ? 1 : -1);
                float s0 = EntryS(e, dir), s1 = ExitS(e, dir);
                if (s1 - s0 < 8) continue;
                float s = Mathf.Lerp(s0, s1 - 4, h2);
                var pos = LanePoint(e, dir, Lane(e, dir, k), s, out _);
                if ((pos - new Vector2(bus.X, bus.Z)).magnitude < 30) continue;
                bool tooClose = false;
                foreach (var o in Cars) if ((new Vector2(o.x, o.z) - pos).sqrMagnitude < 81) { tooClose = true; break; }
                if (tooClose) continue;

                bool taxi = MatLib.Hash(k, 4, 9090) < .25f;
                float hk = MatLib.Hash(k, 1, 6060), hc = MatLib.Hash(k, 2, 6060);
                int kind = taxi ? 0 : hk < .14f && vanPrefab != null ? 1 : hk < .24f && pickupPrefab != null ? 2 : 0;
                var col = taxi ? MatLib.Hex(0xf2b500) : MatLib.Hex(Cols[(int)(MatLib.Hash(k, 5, 9090) * Cols.Length) % Cols.Length]);
                if (kind == 1 && hc < .7f) col = MatLib.Hex(0xf2f2f0);
                if (kind == 2 && hc < .5f) col = MatLib.Hex(0x2f5fa8);
                var pf = kind == 1 ? vanPrefab : kind == 2 ? pickupPrefab : prefab;
                var tail = MatLib.Emissive(MatLib.Hex(0x7a0a0a), MatLib.Hex(0xff2010), .3f);
                var g = pf != null ? SimpleCar.FromPrefab(pf, transform, col, taxi, out tail) : SimpleCar.Build(transform, col, taxi, tail);
                float len = kind == 1 ? 4.7f : kind == 2 ? 5.1f : 4.4f, height = kind == 1 ? 1.95f : kind == 2 ? 1.85f : 1.5f;
                var car = new Car { g = g, tail = tail, v = 6, vmax = (e.Major ? 13 : 9) + MatLib.Hash(k, 6, 9090) * 3, len = len, kind = kind,
                                    edge = e.id, dir = dir, lane = Lane(e, dir, k), s = s };
                if (kind != 0) car.vmax *= .9f;
                Cars.Add(car);
                AddIndicators(car);
                var crb = g.AddComponent<Rigidbody>(); crb.isKinematic = true;
                var cc = g.AddComponent<BoxCollider>(); cc.center = new Vector3(0, .05f + height / 2, 0); cc.size = new Vector3(1.85f, height, len);
                g.AddComponent<TrafficCarRef>().car = car;
                PlaceOsm(car);
            }
        }

        // ---------- lanes ----------
        static int LanesOf(RoadNet.Edge e, int dir) => dir > 0 ? e.lanesF : e.lanesB;
        static int Lane(RoadNet.Edge e, int dir, int k) => (int)(MatLib.Hash(k, 7, 9090) * Mathf.Max(1, LanesOf(e, dir))) % Mathf.Max(1, LanesOf(e, dir));

        /// <summary>Lane centre offset to the right of the travel direction.</summary>
        static float LaneOffset(RoadNet.Edge e, int dir, int lane)
        {
            if (e.oneway) return -e.width / 2 + .3f + (lane + .5f) * RoadNet.LaneW;
            float c = (e.lanesB - e.lanesF) * RoadNet.LaneW / 2;     // divider, right of a→b
            return (dir > 0 ? c : -c) + (lane + .5f) * RoadNet.LaneW;
        }

        float EntryS(RoadNet.Edge e, int dir) => net.Nodes[dir > 0 ? e.a : e.b].radius;
        float ExitS(RoadNet.Edge e, int dir) => e.len - net.Nodes[dir > 0 ? e.b : e.a].radius;
        int ExitNode(RoadNet.Edge e, int dir) => dir > 0 ? e.b : e.a;

        /// <summary>Lane point at s metres from the entry end, with the travel tangent.</summary>
        static Vector2 LanePoint(RoadNet.Edge e, int dir, int lane, float s, out Vector2 t)
        {
            var p = RoadNet.PointAt(e, dir > 0 ? s : e.len - s, out t);
            if (dir < 0) t = -t;
            return p + RoadNet.Right(t) * LaneOffset(e, dir, lane);
        }

        // ---------- signals ----------
        void BuildOsmSignals()
        {
            var pole = MatLib.Flat(MatLib.Hex(0x2b2e33), .5f, .6f);
            var housing = MatLib.Flat(MatLib.Hex(0x16181b), .4f);
            // OSM tags lights on the approach (interior nodes) or on junction nodes: collect stop points per direction
            var pts = new List<(int edge, int dir, float ts)>();
            foreach (var e in net.Edges)
                foreach (var s in e.signals)
                    for (int dir = 1; dir >= -1; dir -= 2)
                        if (LanesOf(e, dir) > 0) pts.Add((e.id, dir, dir > 0 ? s : e.len - s));
            foreach (var n in net.Nodes)
                if (n.signal)
                    foreach (var ei in n.edges)
                    {
                        var e = net.Edges[ei]; int dir = e.b == n.id ? 1 : -1;
                        if (LanesOf(e, dir) > 0) pts.Add((e.id, dir, Mathf.Max(EntryS(e, dir), ExitS(e, dir) - .5f)));
                    }
            foreach (var (ei, dir, ts) in pts)
            {
                var e = net.Edges[ei];
                var p = RoadNet.PointAt(e, dir > 0 ? ts : e.len - ts, out var t); if (dir < 0) t = -t;
                OsmSignal grp = null;
                foreach (var g in osmSignals) if ((g.p - p).magnitude < 45) { grp = g; break; }
                if (grp == null)
                {
                    // the group's main axis: the first approach found (OSM lists the main road's lights first in practice)
                    grp = new OsmSignal { p = p, axis = t, offset = MatLib.Hash((int)p.x, (int)p.y, 4040) * Signal.Cycle };
                    osmSignals.Add(grp);
                }
                // phase axis: along the longest main road among the group's approaches
                float rank = e.len + (e.Major ? 1000 : 0);
                if (rank > grp.bestRank) { grp.bestRank = rank; grp.axis = t; }
                if (!stopLines.TryGetValue((ei, dir), out var list)) stopLines[(ei, dir)] = list = new List<(float, OsmSignal, Vector2, Vector2)>();
                list.Add((ts, grp, p, t));
                {
                    var at = p + RoadNet.Right(t) * (e.width / 2 + .6f);
                    var go = new GameObject("TrafikIsigi");
                    go.transform.SetParent(transform, false);
                    go.transform.SetPositionAndRotation(new Vector3(at.x, .2f, at.y), Quaternion.LookRotation(new Vector3(-t.x, 0, -t.y)));
                    var lamps = new Material[3];
                    for (int k = 0; k < 3; k++) lamps[k] = MatLib.Emissive(k == 0 ? MatLib.Hex(0x3a0a08) : k == 1 ? MatLib.Hex(0x3a2a06) : MatLib.Hex(0x06301a), Color.black, 0);
                    // the Blender signal head (StreetKit, lenses take the switching materials); the old primitives
                    // without the kit, and in tests kept inactive beside it for the A/B
                    bool kitHead = Game.OsmBig && StreetKit.TrafficHead(go, lamps);
                    if (!kitHead || GameSettings.IsTest)
                    {
                        var oldGo = kitHead ? new GameObject("Eski") : go;
                        if (kitHead) oldGo.transform.SetParent(go.transform, false);
                        SimpleCar.Part(oldGo, PrimitiveType.Cylinder, new Vector3(0, 1.6f, 0), new Vector3(.12f, 1.6f, .12f), pole);
                        SimpleCar.Part(oldGo, PrimitiveType.Cube, new Vector3(0, 3.5f, 0), new Vector3(.36f, 1f, .26f), housing);
                        for (int k = 0; k < 3; k++) SimpleCar.Part(oldGo, PrimitiveType.Sphere, new Vector3(0, 3.82f - k * .31f, .14f), new Vector3(.22f, .22f, .05f), lamps[k]);
                        if (kitHead) StreetKit.Pair(go.transform.Find("Kit").gameObject, oldGo);
                    }
                    grp.heads.Add((lamps, t));
                    CamObstacles.Segments.Add((new Vector3(at.x, 0, at.y), new Vector3(at.x, 4.1f, at.y), .5f));
                }
            }
            foreach (var g in osmSignals) g.shown = new int[g.heads.Count];
            foreach (var l in stopLines.Values) l.Sort((a, b) => a.ts.CompareTo(b.ts));
        }

        /// <summary>0 green, 1 yellow, 2 red for traffic heading `t` at this group.</summary>
        int OsmState(OsmSignal g, Vector2 t)
        {
            int axis = Mathf.Abs(Vector2.Dot(t, g.axis)) > .7f ? 0 : 1;
            float c = Mathf.Repeat(simTime + g.offset, Signal.Cycle), half = Signal.Green + Signal.Yellow + Signal.AllRed;
            int greenAxis = c < half ? 0 : 1; float u = c < half ? c : c - half;
            if (axis != greenAxis) return 2;
            return u < Signal.Green ? 0 : u < Signal.Green + Signal.Yellow ? 1 : 2;
        }

        static readonly Color[] LampOn = { MatLib.Hex(0xff2a1a) * 3f, MatLib.Hex(0xffb020) * 3f, MatLib.Hex(0x30ff7a) * 2.6f };

        void UpdateOsmLamps()
        {
            foreach (var g in osmSignals)
                for (int i = 0; i < g.heads.Count; i++)
                {
                    int st = OsmState(g, g.heads[i].approach);
                    if (g.shown[i] == st + 1) continue;
                    g.shown[i] = st + 1;
                    var l = g.heads[i].lamps;
                    for (int k = 0; k < 3; k++) MatLib.SetEmission(l[k], (k == 0 && st == 2) || (k == 1 && st == 1) || (k == 2 && st == 0) ? LampOn[k] : Color.black);
                }
        }

        // ---------- simulation ----------
        void TickOsm(float dt)
        {
            if (net == null) return;
            UpdateOsmLamps();
            SignallingCars = 0;
            int ci = 0;
            foreach (var c in Cars)
            {
                var e = net.Edges[c.edge];
                if (!c.turning && c.nextE == -1 && c.pEdge < 0 && ExitS(e, c.dir) - c.s < 30f) PrePick(c);
                ShowIndicator(c, ci++);
                float fx = Mathf.Sin(c.h), fz = Mathf.Cos(c.h);
                float gap = 99, leadV = 0; bool byCar = false;
                void Consider(float ox, float oz, float len, float ov)
                {
                    float rx = ox - c.x, rz = oz - c.z, f = rx * fx + rz * fz;
                    if (f <= 0 || f > 30) return;
                    if (Mathf.Abs(rx * fz - rz * fx) > 1.7f) return;
                    float gg = f - len;
                    if (gg < gap) { gap = gg; leadV = ov; }
                }
                Consider(bus.X, bus.Z, 5.9f + (c.len - 4.4f) / 2, Mathf.Max(0, bus.V));
                float busGap = gap; bool redAhead = false;
                if (c.ghost <= 0)
                    foreach (var o in Cars)
                    {
                        if (o == c) continue;
                        float before = gap; Consider(o.x, o.z, (c.len + o.len) / 2 + .2f, o.v);
                        if (gap < before) byCar = true;
                    }
                foreach (var w in Pedestrians.Crossing) Consider(w.x, w.y, 1.2f, 0);

                // next traffic light on this edge and direction: a stopped virtual leader at its stop line
                if (!c.turning && stopLines.TryGetValue((c.edge, c.dir), out var lines))
                    foreach (var sl in lines)
                    {
                        if (sl.ts < c.s - 1f) continue;          // already passed
                        if (sl.ts - c.s > 60f) break;
                        int st = OsmState(sl.g, sl.t);
                        if (st != 0)
                        {
                            redAhead = true;
                            float toLine = sl.ts - c.s - 1.5f;
                            bool canStop = toLine > c.v * c.v / (2 * 3.5f) - .5f;
                            if (st == 2 ? toLine > -1f : canStop)
                                if (toLine + 2f < gap) { gap = Mathf.Max(toLine + 2f, .05f); leadV = 0; byCar = false; }
                        }
                        break;
                    }

                float v0 = c.turning ? 5.5f : c.vmax;
                float acc = Idm(c.v, v0, gap, c.v - leadV);
                if (c.stun > 0) { c.stun -= dt; acc = -8; }
                c.v = Mathf.Max(0, c.v + Mathf.Clamp(acc, -8f, IdmA) * dt);
                if (c.v < .15f && byCar) { c.stuck += dt; if (c.stuck > 6) { c.ghost = 2.5f; c.stuck = 0; } } else c.stuck = 0;
                if (c.ghost > 0) c.ghost -= dt;
                int brake = (acc < -.8f || c.v < .3f) ? 1 : 0;
                if (brake != c.brakeShown) { c.brakeShown = brake; MatLib.SetEmission(c.tail, MatLib.Hex(0xff2010) * (brake == 1 ? 2.2f : .3f)); }
                c.honkCd -= dt;
                if (busGap < 8f && gap >= busGap - .01f && c.v < .3f && !redAhead) c.behindBus += dt; else c.behindBus = 0;
                if (c.behindBus > 4f && c.honkCd <= 0) { c.honkCd = 9f; BusAudio.CarHonk(new Vector3(c.x, 1f, c.z), (int)(c.vmax * 10)); }

                Advance(c, c.v * dt);
                PlaceOsm(c);
            }
            RelocateFar();
            CheckBusRedLightOsm();
        }

        void Advance(Car c, float d)
        {
            for (int guard = 0; d > 0 && guard < 4; guard++)
            {
                if (c.turning)
                {
                    float left = c.turnLen - c.turnS;
                    if (d < left) { c.turnS += d; return; }
                    d -= left; c.turning = false;
                    c.edge = c.nEdge; c.dir = c.nDir; c.lane = c.nLane;
                    c.nextE = -1; c.sig = 0;   // on the new street: indicator off, next choice later
                    c.s = EntryS(net.Edges[c.edge], c.dir);
                    continue;
                }
                var e = net.Edges[c.edge];
                float end = ExitS(e, c.dir);
                if (c.s + d < end) { c.s += d; return; }
                d -= Mathf.Max(0, end - c.s); c.s = end;
                StartTurn(c);
            }
        }

        /// <summary>Pick the next edge at the exit node and build the turn curve; respawn at the map edge.</summary>
        readonly List<(int edge, int dir)> optBuf = new List<(int, int)>();

        /// <summary>Edges a car may take at the exit node of its current edge (into `optBuf`).</summary>
        List<(int edge, int dir)> Options(Car c, RoadNet.Node node)
        {
            optBuf.Clear();
            foreach (var ei in node.edges)
            {
                if (ei == c.edge) continue;
                var o = net.Edges[ei]; int od = o.a == node.id ? 1 : -1;
                if (LanesOf(o, od) > 0) optBuf.Add((ei, od));
            }
            return optBuf;
        }

        /// <summary>~30 m before the junction: decide where to go and set the indicator (left/right/none).</summary>
        void PrePick(Car c)
        {
            var e = net.Edges[c.edge];
            var node = net.Nodes[ExitNode(e, c.dir)];
            var opts = Options(c, node);
            if (opts.Count == 0) { c.nextE = -2; c.sig = 0; return; }
            var pick = opts[Random.Range(0, opts.Count)];
            c.nextE = pick.edge; c.nextD = pick.dir;
            var ne = net.Edges[pick.edge];
            LanePoint(e, c.dir, c.lane, ExitS(e, c.dir), out var tin);
            LanePoint(ne, pick.dir, 0, EntryS(ne, pick.dir), out var tout);
            float cross = tin.x * tout.y - tin.y * tout.x;   // > 0: the exit turns counter-clockwise = left
            c.sig = cross > .35f ? -1 : cross < -.35f ? 1 : 0;
        }

        void StartTurn(Car c)
        {
            var e = net.Edges[c.edge];
            var node = net.Nodes[ExitNode(e, c.dir)];
            var opts = Options(c, node);
            if (opts.Count == 0)
            {
                if (node.boundary || e.oneway || entries.Count > 0 && node.edges.Count == 1 && LanesOf(e, -c.dir) == 0) { Respawn(c); return; }
                opts.Add((c.edge, -c.dir));   // dead end: turn around
            }
            // keep a pending choice (waiting to turn left) instead of re-rolling every frame
            var pick = c.pEdge >= 0 ? (c.pEdge, c.pDir) : c.nextE >= 0 && opts.Contains((c.nextE, c.nextD)) ? (c.nextE, c.nextD) : opts[Random.Range(0, opts.Count)];
            var ne = net.Edges[pick.Item1 >= 0 ? pick.Item1 : 0];
            int lane = Mathf.Min(c.lane, Mathf.Max(0, LanesOf(ne, pick.Item2) - 1));
            var p0 = LanePoint(e, c.dir, c.lane, c.s, out var tin);
            var p2 = LanePoint(ne, pick.Item2, lane, EntryS(ne, pick.Item2), out var tout);
            // left turn (right-hand traffic: the exit turns counter-clockwise): give way to oncoming traffic
            bool left = tin.x * tout.y - tin.y * tout.x > .35f;
            if (left && OncomingOsm(node, tin, c))
            {
                if (c.pEdge < 0) LeftYields++;
                c.pEdge = pick.Item1; c.pDir = pick.Item2; c.v = 0;
                return;
            }
            c.pEdge = -1;
            float L = (p2 - p0).magnitude;
            c.t0 = p0; c.t2 = p2; c.t1 = (p0 + tin * L * .5f + p2 - tout * L * .5f) / 2;
            c.turnLen = Mathf.Max(.5f, BezLen(c.t0, c.t1, c.t2)); c.turnS = 0; c.turning = true;
            c.nEdge = pick.Item1; c.nDir = pick.Item2; c.nLane = lane;
        }

        /// <summary>
        /// Real map: anything coming the other way into this node within 28 m (a car on an approach whose direction is
        /// opposite to `tin`, or one crossing the node from that side), or the dolmuş approaching head-on?
        /// </summary>
        bool OncomingOsm(RoadNet.Node node, Vector2 tin, Car self)
        {
            foreach (var o in Cars)
            {
                if (o == self || o.pEdge >= 0) continue;   // others waiting to turn left do not block (no mutual deadlock)
                if (o.turning)
                {
                    var d = o.t2 - o.t0;
                    if ((o.t0 - node.p).sqrMagnitude < (node.radius + 8) * (node.radius + 8) && d.sqrMagnitude > .01f && Vector2.Dot(d.normalized, tin) < -.7f) return true;
                    continue;
                }
                var oe = net.Edges[o.edge];
                if (ExitNode(oe, o.dir) != node.id) continue;
                LanePoint(oe, o.dir, o.lane, ExitS(oe, o.dir), out var ot);
                if (Vector2.Dot(ot, tin) > -.7f) continue;                 // not from the opposite side
                float toEnd = ExitS(oe, o.dir) - o.s;
                if (toEnd < 28f && (o.v > .5f || toEnd < 6f)) return true;
            }
            var bp = new Vector2(bus.X, bus.Z) - node.p;
            if (bp.magnitude < 30f && Mathf.Abs(bus.V) > 1f)
            {
                var f = new Vector2(bus.Fwd.x, bus.Fwd.z);
                if (Vector2.Dot(f, -bp) > 0 && Vector2.Dot(f, tin) < -.7f) return true;
            }
            return false;
        }

        // ---------- bubble (whole-neighbourhood map) ----------
        // The 3 km map would spread the cars thin (and cost CPU for streets nobody sees): cars live within BubbleR of
        // the dolmuş. A car farther than that is moved to a street RingMin–RingMax away, beyond the fog end (300 m):
        // it never pops up in view.
        const float BubbleR = 500f, RingMin = 320f, RingMax = 460f;
        Vector2[] edgeMid;
        readonly List<int> ringBuf = new List<int>();
        int bubbleNext;
        public int BubbleMoves;   // tests

        void RelocateFar()
        {
            if (!Game.OsmBig || Cars.Count == 0) return;
            var b = new Vector2(bus.X, bus.Z);
            for (int k = 0; k < 4; k++)   // a few cars per frame is plenty (a car needs ~10 s to drive 150 m)
            {
                var c = Cars[bubbleNext++ % Cars.Count];
                if ((new Vector2(c.x, c.z) - b).sqrMagnitude > BubbleR * BubbleR && RelocateNear(c, b)) BubbleMoves++;
            }
        }

        /// <summary>Tests (teleports): every car to a random street 40 m – RingMax around p.</summary>
        public void ScatterAround(Vector2 p)
        {
            if (net == null || edgeMid == null) return;
            foreach (var c in Cars) RelocateNear(c, p, 40f, RingMax);
        }

        /// <summary>Puts c on a random street rMin–rMax (default RingMin–RingMax) from p, in a free spot. False if none was found.</summary>
        bool RelocateNear(Car c, Vector2 p, float rMin = RingMin, float rMax = RingMax)
        {
            ringBuf.Clear();
            for (int i = 0; i < edgeMid.Length; i++)
            {
                float dm = (edgeMid[i] - p).magnitude;
                if (dm > rMin - 40 && dm < rMax + 40) ringBuf.Add(i);
            }
            if (ringBuf.Count == 0) return false;
            for (int tries = 0; tries < 12; tries++)
            {
                int ei = ringBuf[Random.Range(0, ringBuf.Count)];
                var e = net.Edges[ei];
                int dir = e.oneway ? 1 : (Random.value < .5f ? 1 : -1);
                float s0 = EntryS(e, dir), s1 = ExitS(e, dir);
                if (s1 - s0 < 8) continue;
                int lane = Random.Range(0, Mathf.Max(1, LanesOf(e, dir)));
                float s = Random.Range(s0, s1 - 4);
                var q = LanePoint(e, dir, lane, s, out _);
                float d = (q - p).magnitude;
                if (d < rMin || d > rMax) continue;
                bool busy = false;
                foreach (var o in Cars) if (o != c && (new Vector2(o.x, o.z) - q).sqrMagnitude < 100) { busy = true; break; }
                if (busy) continue;
                c.pEdge = -1; c.nextE = -1; c.sig = 0; c.turning = false; c.stuck = 0; c.ghost = 0; c.behindBus = 0;
                c.edge = ei; c.dir = dir; c.lane = lane; c.s = s; c.v = Mathf.Min(c.vmax, 8f);
                PlaceOsm(c);
                c.g.transform.SetPositionAndRotation(new Vector3(c.x, .02f, c.z), Quaternion.Euler(0, c.h * Mathf.Rad2Deg, 0));
                return true;
            }
            return false;
        }

        void Respawn(Car c)
        {
            OsmRespawns++;
            c.pEdge = -1; c.nextE = -1; c.sig = 0;
            if (Game.OsmBig && RelocateNear(c, new Vector2(bus.X, bus.Z))) return;   // left the map: back into the bubble
            if (entries.Count == 0) { c.dir = -c.dir; c.s = EntryS(net.Edges[c.edge], c.dir); return; }
            for (int tries = 0; tries < 8; tries++)
            {
                var en = entries[Random.Range(0, entries.Count)];
                var e = net.Edges[en.edge];
                var p = LanePoint(e, en.dir, 0, EntryS(e, en.dir), out _);
                bool busy = false;
                foreach (var o in Cars) if (o != c && (new Vector2(o.x, o.z) - p).sqrMagnitude < 100) { busy = true; break; }
                if (busy) continue;
                c.edge = en.edge; c.dir = en.dir; c.lane = 0; c.s = EntryS(e, en.dir); c.turning = false; c.v = 6;
                return;
            }
            c.v = 0;   // all entries busy: wait at the end of the road and try again next time
        }

        static float BezLen(Vector2 a, Vector2 b, Vector2 c)
        {
            float l = 0; var q = a;
            for (int i = 1; i <= 8; i++) { float t = i / 8f, u = 1 - t; var r = u * u * a + 2 * u * t * b + t * t * c; l += (r - q).magnitude; q = r; }
            return l;
        }

        void PlaceOsm(Car c)
        {
            Vector2 p, t;
            if (c.turning)
            {
                float u = Mathf.Clamp01(c.turnS / c.turnLen), w = 1 - u;
                p = w * w * c.t0 + 2 * w * u * c.t1 + u * u * c.t2;
                t = (2 * w * (c.t1 - c.t0) + 2 * u * (c.t2 - c.t1)).normalized;
            }
            else p = LanePoint(net.Edges[c.edge], c.dir, c.lane, c.s, out t);
            c.x = p.x; c.z = p.y; c.h = Mathf.Atan2(t.x, t.y);
            if (FarCull.CanSkip(c.x, 1f, c.z, 3f, c.g.GetHashCode())) return;   // fully fogged: the transform may wait (≤ 8 frames)
            c.g.transform.SetPositionAndRotation(new Vector3(c.x, .02f, c.z), Quaternion.Euler(0, c.h * Mathf.Rad2Deg, 0));
        }

        /// <summary>Fine when the dolmuş passes a signal node of its own direction against red.</summary>
        void CheckBusRedLightOsm()
        {
            if (osmRedCooldown > 0) { osmRedCooldown--; return; }
            if (Mathf.Abs(bus.V) < 3) return;
            var bp = new Vector2(bus.X, bus.Z); var f = new Vector2(bus.Fwd.x, bus.Fwd.z);
            foreach (var lines in stopLines.Values)
                foreach (var sl in lines)
                {
                    // crossing this stop line in its own direction (within half a road of it)
                    if (Vector2.Dot(f, sl.t) < .7f) continue;
                    var d = bp - sl.p;
                    if (Mathf.Abs(Vector2.Dot(d, sl.t)) > 2.5f || Mathf.Abs(Vector2.Dot(d, RoadNet.Right(sl.t))) > 6f) continue;
                    if (OsmState(sl.g, sl.t) == 2)
                    {
                        RedLightFines++;
                        Hud.Toast("Kırmızı ışıkta geçtin! −50 TL", urgent: true);
                        osmRedCooldown = 120;
                    }
                    return;
                }
        }
    }
}
